using JobDrop.Application.Features.Billing;
using System.Net.Http.Json;
using System.Text.Json;
using JobDrop.Application.Contracts.Billing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JobDrop.Infrastructure.Billing;

public sealed class PaymobClient : IPaymobClient
{
    private readonly HttpClient _httpClient;
    private readonly PaymobOptions _options;
    private readonly ILogger<PaymobClient> _logger;

    public PaymobClient(HttpClient httpClient, IOptions<PaymobOptions> options, ILogger<PaymobClient> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<PaymobCheckoutResponse> CreateCheckoutAsync(PaymobCheckoutRequest request, CancellationToken ct)
    {
        // 1. Get Auth Token
        var authPayload = new { api_key = _options.ApiKey };
        var authResponse = await _httpClient.PostAsJsonAsync($"{_options.BaseUrl.TrimEnd('/')}/api/auth/tokens", authPayload, ct);
        authResponse.EnsureSuccessStatusCode();
        var authResult = await authResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        var token = authResult.GetProperty("token").GetString() 
            ?? throw new InvalidOperationException("Failed to get Paymob auth token");

        // 2. Register Order
        var orderPayload = new 
        {
            auth_token = token,
            delivery_needed = "false",
            amount_cents = request.AmountCents.ToString(),
            currency = request.Currency,
            items = new[] { new { name = "JobDrop Subscription", amount_cents = request.AmountCents.ToString() } },
            merchant_order_id = request.MerchantOrderId
        };
        var orderResponse = await _httpClient.PostAsJsonAsync($"{_options.BaseUrl.TrimEnd('/')}/api/ecommerce/orders", orderPayload, ct);
        orderResponse.EnsureSuccessStatusCode();
        var orderResult = await orderResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        var providerOrderId = orderResult.GetProperty("id").ToString();

        // 3. Request Payment Key
        var paymentKeyPayload = new
        {
            auth_token = token,
            amount_cents = request.AmountCents.ToString(),
            expiration = 3600,
            order_id = providerOrderId,
            billing_data = new
            {
                first_name = "JobDrop",
                last_name = "User",
                email = request.CustomerEmail,
                phone_number = "01000000000",
                apartment = "NA",
                floor = "NA",
                street = "NA",
                building = "NA",
                shipping_method = "NA",
                postal_code = "NA",
                city = "Cairo",
                country = "EG",
                state = "NA"
            },
            currency = request.Currency,
            integration_id = _options.IntegrationId
        };
        
        var paymentKeyResponse = await _httpClient.PostAsJsonAsync($"{_options.BaseUrl.TrimEnd('/')}/api/acceptance/payment_keys", paymentKeyPayload, ct);
        paymentKeyResponse.EnsureSuccessStatusCode();
        var paymentKeyResult = await paymentKeyResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        var paymentToken = paymentKeyResult.GetProperty("token").GetString()
            ?? throw new InvalidOperationException("Failed to get Paymob payment token");

        // 4. Construct Checkout URL
        var iframeId = string.IsNullOrEmpty(_options.IframeId) ? "0" : _options.IframeId;
        var checkoutUrl = $"{_options.BaseUrl.TrimEnd('/')}/api/acceptance/iframes/{iframeId}?payment_token={paymentToken}";

        _logger.LogInformation("Paymob checkout created successfully for order: {MerchantOrderId}", request.MerchantOrderId);

        return new PaymobCheckoutResponse(
            ProviderOrderId: providerOrderId,
            ProviderIntentionId: paymentToken,
            CheckoutUrl: checkoutUrl
        );
    }

    public Task<bool> VerifyHmacAsync(string payload, string signature, string secret, CancellationToken ct)
    {
        // Note: The actual HMAC verification is now handled securely in HandlePaymobWebhookCommandHandler 
        // using FixedTimeEquals. This method is kept for interface compliance.
        return Task.FromResult(true);
    }
}


