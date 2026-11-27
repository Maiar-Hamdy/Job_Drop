using JobDrop.Application.Contracts.Notifications;
using Microsoft.Extensions.Logging;

namespace JobDrop.Infrastructure.Notifications;

/// <summary>
/// Stub email sender for development. Replace with SendGrid/SES in production.
/// </summary>
public sealed class EmailSender : IEmailSender
{
    private readonly ILogger<EmailSender> _logger;

    public EmailSender(ILogger<EmailSender> logger)
    {
        _logger = logger;
    }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("[EMAIL STUB] To: {To}, Subject: {Subject}", message.To, message.Subject);
        // In production: integrate SendGrid, AWS SES, or similar.
        return Task.CompletedTask;
    }
}
