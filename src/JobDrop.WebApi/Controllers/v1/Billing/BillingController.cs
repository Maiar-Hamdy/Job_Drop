using Microsoft.AspNetCore.Http;
using JobDrop.Application.Features.Billing.Commands;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace JobDrop.WebApi.Controllers.v1.Billing;

[ApiController]
[Route("api/v1/billing")]
public sealed class BillingController : ControllerBase
{
    private readonly ISender _sender;
    public BillingController(ISender sender) => _sender = sender;

    [Authorize]
    [HttpPost("checkouts")]
    public async Task<IActionResult> Checkout([FromBody] CheckoutRequest request, CancellationToken ct)
    {
        var result = await _sender.Send(new CreateCheckoutCommand(request.PlanCode, request.MarketCode), ct);
        return Ok(result);
    }

        [AllowAnonymous]
    [HttpPost("webhooks/paymob")]
    [RequestSizeLimit(65536)]
    public async Task<IActionResult> PaymobWebhook([FromQuery] string hmac, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(hmac))
        {
            return Unauthorized(new { error = "Missing HMAC signature" });
        }

        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync();
        
        // Handler returns HTTP status code (200, 401, 404) based on validation
        var statusCode = await _sender.Send(new HandlePaymobWebhookCommand(body, hmac), ct);

        return statusCode switch
        {
            200 => Ok(new { status = "processed" }),
            401 => Unauthorized(new { error = "Invalid HMAC signature or payload mismatch" }),
            404 => NotFound(new { error = "Order not found" }),
            _ => StatusCode(500, new { error = "Internal server error" })
        };
    }
}

public sealed record CheckoutRequest(string PlanCode, string MarketCode);
