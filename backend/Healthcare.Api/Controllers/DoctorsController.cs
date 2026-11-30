using Healthcare.Api.Data;
using Healthcare.Api.DTOs;
using Healthcare.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Healthcare.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class DoctorsController(HealthcareDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<Doctor>>> GetDoctors(
        CancellationToken cancellationToken)
    {
        var doctors = await db.Doctors
            .AsNoTracking()
            .OrderBy(doctor => doctor.Name)
            .ToListAsync(cancellationToken);

        return Ok(doctors);
    }

    [HttpGet("{doctorId:int}/slots")]
    public async Task<ActionResult<IReadOnlyList<SlotResponse>>> GetAvailableSlots(
        int doctorId,
        CancellationToken cancellationToken)
    {
        if (!await db.Doctors.AnyAsync(doctor => doctor.Id == doctorId, cancellationToken))
        {
            return NotFound();
        }

        var slots = await db.Slots
            .AsNoTracking()
            .Where(slot => slot.DoctorId == doctorId && !slot.IsBooked && slot.StartTime > DateTimeOffset.UtcNow)
            .OrderBy(slot => slot.StartTime)
            .Select(slot => new SlotResponse(slot.Id, slot.StartTime))
            .ToListAsync(cancellationToken);

        return Ok(slots);
    }
}
