using System.ComponentModel.DataAnnotations;

namespace Healthcare.Api.DTOs;

/// <summary>Identifies the appointment slot to pay for.</summary>
public sealed record CreateAppointmentPaymentRequest
{
    [Range(1, int.MaxValue)]
    public int SlotId { get; init; }
}
