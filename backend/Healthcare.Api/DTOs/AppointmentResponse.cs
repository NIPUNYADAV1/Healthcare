namespace Healthcare.Api.DTOs;

/// <summary>Represents an appointment returned to a patient or clinician.</summary>
public sealed record AppointmentResponse(
    int Id,
    string PatientName,
    string PatientEmail,
    int DoctorId,
    string DoctorName,
    int SlotId,
    DateTimeOffset StartTime,
    string Status);
