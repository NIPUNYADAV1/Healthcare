namespace Healthcare.Api.Models;

public sealed class Doctor
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Specialty { get; set; }
    public required string Location { get; set; }
    public required string Credentials { get; set; }
    public decimal Rating { get; set; }
    public int ExperienceYears { get; set; }
    public required string Biography { get; set; }
}
