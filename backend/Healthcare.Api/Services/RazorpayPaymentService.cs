using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace Healthcare.Api.Services;

public sealed class RazorpayPaymentService(HttpClient httpClient, IConfiguration configuration)
    : IRazorpayPaymentService
{
    private const string ApiBaseUrl = "https://api.razorpay.com/v1";
    private readonly string keyId = configuration["Razorpay:KeyId"] ?? string.Empty;
    private readonly string keySecret = configuration["Razorpay:KeySecret"] ?? string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(keyId)
        && !string.IsNullOrWhiteSpace(keySecret);

    public string KeyId => keyId;

    public async Task<string> CreateOrderAsync(
        int patientId,
        int slotId,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Post, $"{ApiBaseUrl}/orders");
        request.Content = JsonContent.Create(new
        {
            amount = 50_000,
            currency = "INR",
            receipt = Guid.NewGuid().ToString("N"),
            notes = new
            {
                patient_id = patientId.ToString(),
                slot_id = slotId.ToString()
            }
        });

        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var order = await response.Content.ReadFromJsonAsync<RazorpayOrderResponse>(
            cancellationToken: cancellationToken);
        return order?.Id ?? throw new InvalidOperationException(
            "Razorpay returned an order without an ID.");
    }

    public bool VerifySignature(string orderId, string paymentId, string signature)
    {
        if (!IsConfigured || string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        var message = Encoding.UTF8.GetBytes($"{orderId}|{paymentId}");
        var secret = Encoding.UTF8.GetBytes(keySecret);
        var expectedSignature = HMACSHA256.HashData(secret, message);

        try
        {
            var suppliedSignature = Convert.FromHexString(signature);
            return suppliedSignature.Length == expectedSignature.Length
                && CryptographicOperations.FixedTimeEquals(expectedSignature, suppliedSignature);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public async Task<RazorpayPaymentDetails> CaptureOrGetPaymentAsync(
        string paymentId,
        CancellationToken cancellationToken)
    {
        var payment = await GetPaymentAsync(paymentId, cancellationToken);
        if (payment.Status == "authorized")
        {
            using var request = CreateRequest(
                HttpMethod.Post,
                $"{ApiBaseUrl}/payments/{Uri.EscapeDataString(paymentId)}/capture");
            request.Content = JsonContent.Create(new
            {
                amount = payment.Amount,
                currency = payment.Currency
            });

            using var response = await httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            payment = await response.Content.ReadFromJsonAsync<RazorpayPaymentResponse>(
                cancellationToken: cancellationToken)
                ?? throw new InvalidOperationException("Razorpay returned an empty capture response.");
        }

        return new RazorpayPaymentDetails(
            payment.OrderId,
            payment.Amount,
            payment.Currency,
            payment.Status);
    }

    public async Task RefundPaymentAsync(
        string paymentId,
        int amount,
        CancellationToken cancellationToken)
    {
        using (var lookupRequest = CreateRequest(
                   HttpMethod.Get,
                   $"{ApiBaseUrl}/payments/{Uri.EscapeDataString(paymentId)}/refunds"))
        using (var lookupResponse = await httpClient.SendAsync(lookupRequest, cancellationToken))
        {
            lookupResponse.EnsureSuccessStatusCode();
            var refunds = await lookupResponse.Content.ReadFromJsonAsync<RazorpayRefundsResponse>(
                cancellationToken: cancellationToken);
            if (refunds?.Items?.Any(refund =>
                    refund.Amount == amount
                    && refund.Status is "pending" or "processed") == true)
            {
                return;
            }
        }

        using var request = CreateRequest(
            HttpMethod.Post,
            $"{ApiBaseUrl}/payments/{Uri.EscapeDataString(paymentId)}/refund");
        request.Content = JsonContent.Create(new { amount });

        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private async Task<RazorpayPaymentResponse> GetPaymentAsync(
        string paymentId,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(
            HttpMethod.Get,
            $"{ApiBaseUrl}/payments/{Uri.EscapeDataString(paymentId)}");
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<RazorpayPaymentResponse>(
            cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Razorpay returned an empty payment response.");
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string uri)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("Razorpay credentials are not configured.");
        }

        var request = new HttpRequestMessage(method, uri);
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{keyId}:{keySecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        return request;
    }

    private sealed record RazorpayOrderResponse(
        [property: JsonPropertyName("id")] string Id);

    private sealed record RazorpayPaymentResponse(
        [property: JsonPropertyName("order_id")] string OrderId,
        [property: JsonPropertyName("amount")] int Amount,
        [property: JsonPropertyName("currency")] string Currency,
        [property: JsonPropertyName("status")] string Status);

    private sealed record RazorpayRefundsResponse(
        [property: JsonPropertyName("items")] IReadOnlyList<RazorpayRefundResponse>? Items);

    private sealed record RazorpayRefundResponse(
        [property: JsonPropertyName("amount")] int Amount,
        [property: JsonPropertyName("status")] string Status);
}
