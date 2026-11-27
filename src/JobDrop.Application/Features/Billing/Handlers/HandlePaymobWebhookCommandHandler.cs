using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JobDrop.Application.Contracts.Billing;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Application.Features.Billing;
using JobDrop.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

// Namespace aliases to avoid conflicts
using PaymentEntity = global::JobDrop.Domain.Entities.Billing.Payment;
using WebhookEventEntity = global::JobDrop.Domain.Entities.Billing.PaymentWebhookEvent;
using SubscriptionEntity = global::JobDrop.Domain.Entities.Billing.Subscription;

namespace JobDrop.Application.Features.Billing.Handlers;

public sealed class HandlePaymobWebhookCommandHandler : IRequestHandler<Commands.HandlePaymobWebhookCommand, int>
{
    private readonly IApplicationDbContext _db;
    private readonly IPaymobClient _paymob;
    private readonly PaymobOptions _paymobOptions;
    private readonly ILogger<HandlePaymobWebhookCommandHandler> _logger;

    public HandlePaymobWebhookCommandHandler(
        IApplicationDbContext db,
        IPaymobClient paymob,
        IOptions<PaymobOptions> paymobOptions,
        ILogger<HandlePaymobWebhookCommandHandler> logger)
    {
        _db = db;
        _paymob = paymob;
        _paymobOptions = paymobOptions.Value;
        _logger = logger;
    }

    public async Task<int> Handle(Commands.HandlePaymobWebhookCommand request, CancellationToken cancellationToken)
    {
        // 1. Enforce 64KB body limit (also enforced at controller level)
        if (request.RawPayload.Length > 64 * 1024)
        {
            _logger.LogWarning("Webhook payload exceeds 64KB limit");
            return 401;
        }

        // 2. Parse Payload first to extract fields for HMAC verification
        using var jsonDoc = JsonDocument.Parse(request.RawPayload);
        var root = jsonDoc.RootElement;

        if (!root.TryGetProperty("obj", out var objElement))
        {
            _logger.LogWarning("Missing 'obj' in webhook payload");
            return 404;
        }

        // Paymob HMAC is computed over specific concatenated fields from the 'obj' object
        // Order: amount_cents.created_at.currency.error_occured.has_parent_transaction.id.integration_id.is_3d_secure.is_auth.is_capture.is_standalone_payment.is_voided.order.owner.pending.source_data.pan.source_data.sub_type.source_data.type.success
        var hmacFields = new[]
        {
            GetJsonValue(objElement, "amount_cents"),
            GetJsonValue(objElement, "created_at"),
            GetJsonValue(objElement, "currency"),
            GetJsonValue(objElement, "error_occured"),
            GetJsonValue(objElement, "has_parent_transaction"),
            GetJsonValue(objElement, "id"),
            GetJsonValue(objElement, "integration_id"),
            GetJsonValue(objElement, "is_3d_secure"),
            GetJsonValue(objElement, "is_auth"),
            GetJsonValue(objElement, "is_capture"),
            GetJsonValue(objElement, "is_standalone_payment"),
            GetJsonValue(objElement, "is_voided"),
            GetJsonValue(objElement, "order"),
            GetJsonValue(objElement, "owner"),
            GetJsonValue(objElement, "pending"),
            GetJsonValue(objElement, "source_data.pan"),
            GetJsonValue(objElement, "source_data.sub_type"),
            GetJsonValue(objElement, "source_data.type"),
            GetJsonValue(objElement, "success")
        };

        var concatenatedString = string.Join("", hmacFields);
        var secretBytes = Encoding.UTF8.GetBytes(_paymobOptions.HmacSecret);
        var expectedHashBytes = HMACSHA512.HashData(secretBytes, Encoding.UTF8.GetBytes(concatenatedString));

        byte[] providedHashBytes;
        try
        {
            providedHashBytes = Convert.FromHexString(request.Signature);
        }
        catch (FormatException)
        {
            _logger.LogWarning("Invalid signature format provided by Paymob");
            return 401;
        }

        // FIXED-TIME COMPARISON to prevent Timing Attacks
        if (!CryptographicOperations.FixedTimeEquals(expectedHashBytes, providedHashBytes))
        {
            _logger.LogWarning("HMAC validation failed (timing-safe comparison).");
            return 401;
        }

        // 3. STRICTLY bind to the signed 'order.id'
        if (!objElement.TryGetProperty("order", out var orderElement) ||
            !orderElement.TryGetProperty("id", out var orderIdElement))
        {
            _logger.LogWarning("Missing 'order.id' in webhook payload");
            return 404;
        }

        var providerOrderId = orderIdElement.GetString();
        var isSuccess = objElement.GetProperty("success").GetBoolean();
        var transactionId = objElement.GetProperty("id").GetString() ?? "unknown";

        // 4. Find payment by the SIGNED providerOrderId (NEVER trust merchant_order_id)
        var payment = await _db.Payments
            .FirstOrDefaultAsync(p => p.ProviderOrderId == providerOrderId, cancellationToken);

        if (payment == null)
        {
            _logger.LogWarning("Payment not found for signed order.id: {OrderId}", providerOrderId);
            return 404;
        }

        // S-04: Verify amount, currency, and integration_id match the stored payment
        var webhookAmountCents = GetJsonValue(objElement, "amount_cents");
        if (long.TryParse(webhookAmountCents, out var parsedAmount) && parsedAmount != payment.AmountCents)
        {
            _logger.LogWarning("Amount mismatch: webhook={WebhookAmount}, stored={StoredAmount}", parsedAmount, payment.AmountCents);
            return 401;
        }

        var webhookCurrency = GetJsonValue(objElement, "currency");
        if (!string.IsNullOrEmpty(webhookCurrency) && webhookCurrency != payment.Currency)
        {
            _logger.LogWarning("Currency mismatch: webhook={WebhookCurrency}, stored={StoredCurrency}", webhookCurrency, payment.Currency);
            return 401;
        }

        var webhookIntegrationId = GetJsonValue(objElement, "integration_id");
        if (!string.IsNullOrEmpty(webhookIntegrationId) && webhookIntegrationId != _paymobOptions.IntegrationId)
        {
            _logger.LogWarning("Integration ID mismatch: webhook={WebhookIntegrationId}, expected={ExpectedIntegrationId}", webhookIntegrationId, _paymobOptions.IntegrationId);
            return 401;
        }

        // 5. Idempotent state transition
        var stateBucket = isSuccess ? "Success" : "Failed";
        var dedupKey = $"paymob:{transactionId}:{stateBucket}";

        var existingEvent = await _db.PaymentWebhookEvents
            .AnyAsync(e => e.EventStateKey == dedupKey, cancellationToken);

        if (existingEvent)
        {
            _logger.LogInformation("Webhook already processed (idempotent): {DedupKey}", dedupKey);
            return 200;
        }

        // 6. Update Payment Status
        if (isSuccess)
        {
            payment.MarkPaid(transactionId);
        }
        else
        {
            payment.MarkFailed();
        }

        // 7. Record Webhook Event
        var webhookEvent = new WebhookEventEntity
        {
            EventStateKey = dedupKey,
            ProviderTransactionId = transactionId,
            PayloadHash = ComputeSha256(request.RawPayload)
        };
        _db.PaymentWebhookEvents.Add(webhookEvent);

        // 8. Activate Subscription Atomically (if success)
        if (isSuccess && payment.SubscriptionId.HasValue)
        {
            var subscription = await _db.Subscriptions
                .FirstOrDefaultAsync(s => s.Id == payment.SubscriptionId, cancellationToken);
            subscription?.Activate();
        }

        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Webhook processed successfully for order: {OrderId}", providerOrderId);
        return 200;
    }

    private static string GetJsonValue(JsonElement element, string path)
    {
        var parts = path.Split('.');
        var current = element;
        foreach (var part in parts)
        {
            if (current.TryGetProperty(part, out var next))
            {
                current = next;
            }
            else
            {
                return "";
            }
        }
        return current.ValueKind == JsonValueKind.String ? current.GetString() ?? "" : current.ToString();
    }

    private static string ComputeSha256(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes);
    }
}

