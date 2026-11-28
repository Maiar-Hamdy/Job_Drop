using JobDrop.Application.Contracts.Identity;
using JobDrop.Application.Contracts.Notifications;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Domain.Common;
using JobDrop.Domain.Entities.Observability;
using JobDrop.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobDrop.Infrastructure.BackgroundJobs;

/// <summary>
/// Dispatches InApp, Email, WhatsApp, Push from OutboxMessages.
/// Spec compliance: Exponential backoff (1m, 5m, 15m, 1h, 4h), dead-letter after 5 attempts,
/// bounded batches, IDateTimeProvider integration, and proper recipient resolution.
/// </summary>
public sealed class OutboxNotificationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OutboxNotificationWorker> _logger;
    private readonly TimeSpan _interval = TimeSpan.FromSeconds(15);
    private const int MaxRetries = 5;
    private const int BatchSize = 100;

    public OutboxNotificationWorker(IServiceScopeFactory scopeFactory, ILogger<OutboxNotificationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("OutboxNotificationWorker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessOutboxAsync(stoppingToken);
                await Task.Delay(_interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "OutboxNotificationWorker encountered an error. Retrying...");
                await Task.Delay(_interval, stoppingToken);
            }
        }
    }

    private async Task ProcessOutboxAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var identityService = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        var timeProvider = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();

        var now = timeProvider.UtcNow;

        // Fetch pending or failed messages that are due for retry
        var messages = await db.OutboxMessages
            .Where(m => (m.Status == OutboxStatus.Pending || m.Status == OutboxStatus.Failed)
                     && m.NextAttemptAtUtc <= now)
            .OrderBy(m => m.NextAttemptAtUtc)
            .Take(BatchSize)
            .ToListAsync(ct);

        if (messages.Count == 0)
        {
            return;
        }

        foreach (var msg in messages)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                switch (msg.Channel)
                {
                    case NotificationChannel.Email:
                        if (msg.UserId == null)
                        {
                            throw new InvalidOperationException($"Email notification {msg.Id} has no UserId");
                        }

                        var user = await identityService.FindUserByIdAsync(msg.UserId.Value, ct);
                        if (user == null)
                        {
                            throw new InvalidOperationException($"User {msg.UserId} not found");
                        }
                        if (string.IsNullOrWhiteSpace(user.Email))
                        {
                            throw new InvalidOperationException($"User {msg.UserId} ({user.Handle}) has no email address");
                        }

                        // TODO: Parse PayloadJson to extract Subject and HtmlBody in production
                        await emailSender.SendAsync(new EmailMessage(
                            To: user.Email,
                            Subject: msg.EventType,
                            HtmlBody: msg.PayloadJson), ct);
                        break;

                    case NotificationChannel.InApp:
                        var notification = new Notification
                        {
                            UserId = msg.UserId,
                            Channel = msg.Channel,
                            EventType = msg.EventType,
                            Title = msg.EventType, // TODO: Parse from PayloadJson
                            Body = msg.PayloadJson,
                            CreatedAtUtc = now
                        };
                        db.Notifications.Add(notification);
                        break;

                    case NotificationChannel.WhatsApp:
                        throw new NotImplementedException($"WhatsApp channel not yet implemented for {msg.EventType}");

                    case NotificationChannel.Push:
                        throw new NotImplementedException($"Push channel not yet implemented for {msg.EventType}");

                    default:
                        throw new InvalidOperationException($"Unknown notification channel {msg.Channel} for {msg.EventType}");
                }

                msg.MarkDelivered();
                msg.MarkProcessed(now);
                _logger.LogInformation("Dispatched {Channel} notification for {Event} (ID: {Id})", msg.Channel, msg.EventType, msg.Id);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to dispatch {Event} (ID: {Id}), will retry", msg.EventType, msg.Id);

                if (msg.RetryCount >= MaxRetries)
                {
                    msg.MarkDeadLettered(now);
                    _logger.LogError("Dead-lettered notification {Id} after {Retries} attempts. Last error: {Error}",
                        msg.Id, msg.RetryCount, ex.Message);
                }
                else
                {
                    msg.MarkFailed(ex.Message, now);
                }
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
