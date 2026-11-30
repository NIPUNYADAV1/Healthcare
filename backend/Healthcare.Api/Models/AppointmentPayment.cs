namespace Healthcare.Api.Models;

public sealed class AppointmentPayment
{
    public required string PaymentOrderId { get; set; }
    public int PatientId { get; set; }
    public int SlotId { get; set; }
    public int Amount { get; set; }
    public required string Currency { get; set; }
    public required string Status { get; set; }
    public string? RazorpayPaymentId { get; set; }
    public int? AppointmentId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
