namespace Healthcare.Api.DTOs;

public sealed record PatientRegisterRequest(string Name, string Email, string Password);
