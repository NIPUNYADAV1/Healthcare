using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Healthcare.Api.Data;
using Healthcare.Api.DTOs;
using Healthcare.Api.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Healthcare.Api.Controllers;

[ApiController]
[Route("api/patient-auth")]
public sealed class PatientAuthController(HealthcareDbContext db) : ControllerBase
{
    private readonly PasswordHasher<Patient> passwordHasher = new();

    [HttpPost("register")]
    public async Task<IActionResult> Register(
        PatientRegisterRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(request.Name) ||
            !new EmailAddressAttribute().IsValid(email) ||
            request.Password.Length < 12)
        {
            return BadRequest(new
            {
                message = "Enter your name, a valid email, and a password with at least 12 characters."
            });
        }

        if (await db.Patients.AnyAsync(patient => patient.Email == email, cancellationToken))
        {
            return Conflict(new { message = "An account with this email already exists." });
        }

        var patient = new Patient
        {
            Name = request.Name.Trim(),
            Email = email,
            PasswordHash = string.Empty
        };
        patient.PasswordHash = passwordHasher.HashPassword(patient, request.Password);
        db.Patients.Add(patient);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is MySqlException { Number: 1062 })
        {
            return Conflict(new { message = "An account with this email already exists." });
        }

        await SignInPatient(patient);
        return Ok(new { patientName = patient.Name, patientEmail = patient.Email });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(
        PatientLoginRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var patient = await db.Patients
            .FirstOrDefaultAsync(candidate => candidate.Email == email, cancellationToken);
        if (patient is null ||
            passwordHasher.VerifyHashedPassword(patient, patient.PasswordHash, request.Password)
            == PasswordVerificationResult.Failed)
        {
            return Unauthorized(new { message = "Email or password is incorrect." });
        }

        await SignInPatient(patient);
        return Ok(new { patientName = patient.Name });
    }

    [HttpGet("session")]
    public async Task<IActionResult> Session()
    {
        var result = await HttpContext.AuthenticateAsync("PatientCookie");
        var isPatient = result.Succeeded && result.Principal?.IsInRole("Patient") == true;
        return Ok(new
        {
            authenticated = isPatient,
            patientName = isPatient ? result.Principal?.Identity?.Name : null,
            patientEmail = isPatient ? result.Principal?.FindFirstValue(ClaimTypes.Email) : null
        });
    }

    [Authorize(Policy = "Patient")]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync("PatientCookie");
        return NoContent();
    }

    private async Task SignInPatient(Patient patient)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, patient.Id.ToString()),
            new Claim(ClaimTypes.Name, patient.Name),
            new Claim(ClaimTypes.Email, patient.Email),
            new Claim(ClaimTypes.Role, "Patient")
        };

        await HttpContext.SignInAsync(
            "PatientCookie",
            new ClaimsPrincipal(new ClaimsIdentity(
                claims,
                "PatientCookie")));
    }
}
