using System.Threading;
using System.Threading.Tasks;
using JobDrop.Application.Contracts.Notifications;
using Microsoft.Extensions.Logging;

namespace JobDrop.Infrastructure.Notifications;

/// <summary>
/// STUB implementation for local development. 
/// Sprint 2 will implement real SMTP/SendGrid integration.
/// </summary>
public class EmailSender : IEmailSender
{
    private readonly ILogger<EmailSender> _logger;

    public EmailSender(ILogger<EmailSender> logger)
    {
        _logger = logger;
    }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("STUB: Email would be sent to {To} with subject '{Subject}'", message.To, message.Subject);
        return Task.CompletedTask;
    }
}