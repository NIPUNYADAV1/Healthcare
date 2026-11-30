using Healthcare.Api.Data;
using Healthcare.Api.DTOs;
using Healthcare.Api.Models;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Healthcare.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class PrescriptionsController(HealthcareDbContext db) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = "Patient")]
    public async Task<ActionResult<IReadOnlyList<PrescriptionResponse>>> GetPrescriptions(
        CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var patientId))
        {
            return Unauthorized();
        }

        var prescriptions = await db.Prescriptions
            .AsNoTracking()
            .Where(prescription => prescription.PatientId == patientId)
            .OrderByDescending(prescription => prescription.IssuedOn)
            .Select(prescription => new PrescriptionResponse(
                prescription.Id,
                prescription.DoctorName,
                prescription.Medication,
                prescription.Instructions,
                prescription.IssuedOn))
            .ToListAsync(cancellationToken);

        return Ok(prescriptions);
    }
}
