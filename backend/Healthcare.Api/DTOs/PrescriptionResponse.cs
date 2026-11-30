namespace Healthcare.Api.DTOs;

public sealed record PrescriptionResponse(
    int Id,
    string DoctorName,
    string Medication,
    string Instructions,
    DateOnly IssuedOn);
