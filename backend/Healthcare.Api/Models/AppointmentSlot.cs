namespace Healthcare.Api.Models;

public sealed class AppointmentSlot
{
    public int Id { get; set; }
    public int DoctorId { get; set; }
    public required Doctor Doctor { get; set; }
    public DateTimeOffset StartTime { get; set; }
    public bool IsBooked { get; set; }
}
