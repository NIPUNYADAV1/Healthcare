namespace Healthcare.Api.Models;

public sealed class Appointment
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public required Patient Patient { get; set; }
    public int DoctorId { get; set; }
    public required Doctor Doctor { get; set; }
    public int SlotId { get; set; }
    public required AppointmentSlot Slot { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
