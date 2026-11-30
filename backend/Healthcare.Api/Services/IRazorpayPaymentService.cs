namespace Healthcare.Api.Services;

public interface IRazorpayPaymentService
{
    bool IsConfigured { get; }
    string KeyId { get; }

    Task<string> CreateOrderAsync(int patientId, int slotId, CancellationToken cancellationToken);
    bool VerifySignature(string orderId, string paymentId, string signature);
    Task<RazorpayPaymentDetails> CaptureOrGetPaymentAsync(
        string paymentId,
        CancellationToken cancellationToken);
    Task RefundPaymentAsync(string paymentId, int amount, CancellationToken cancellationToken);
}

public sealed record RazorpayPaymentDetails(
    string OrderId,
    int Amount,
    string Currency,
    string Status);
