namespace Healthcare.Api.Models;

public sealed class Prescription
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public required Patient Patient { get; set; }
    public required string DoctorName { get; set; }
    public required string Medication { get; set; }
    public required string Instructions { get; set; }
    public DateOnly IssuedOn { get; set; }
}
