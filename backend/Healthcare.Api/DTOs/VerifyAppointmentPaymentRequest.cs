using System.ComponentModel.DataAnnotations;

namespace Healthcare.Api.DTOs;

/// <summary>Contains Razorpay Checkout's response for server-side verification.</summary>
public sealed record VerifyAppointmentPaymentRequest
{
    [Required, StringLength(50)]
    public required string RazorpayOrderId { get; init; }

    [Required, StringLength(50)]
    public required string RazorpayPaymentId { get; init; }

    [Required, StringLength(128)]
    public required string RazorpaySignature { get; init; }
}
