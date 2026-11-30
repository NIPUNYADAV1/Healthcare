namespace Healthcare.Api.DTOs;

/// <summary>Provides Razorpay order details needed to open Test Mode Checkout.</summary>
public sealed record AppointmentPaymentOrderResponse(
    string OrderId,
    string KeyId,
    int Amount,
    string Currency,
    string Name,
    string Description);
