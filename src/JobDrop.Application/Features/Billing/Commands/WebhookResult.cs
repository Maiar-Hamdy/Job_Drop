namespace JobDrop.Application.Features.Billing.Commands;

public enum WebhookResult
{
    Success,
    Duplicate,
    InvalidSignature,
    UnknownOrder,
    Pending
}