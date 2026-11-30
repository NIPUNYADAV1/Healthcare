using System.Security.Claims;
using Healthcare.Api.Data;
using Healthcare.Api.DTOs;
using Healthcare.Api.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Healthcare.Api.Controllers;

[ApiController]
[Route("api/doctor-auth")]
public sealed class DoctorAuthController(
    HealthcareDbContext db,
    IConfiguration configuration) : ControllerBase
{
    [HttpPost("login")]
    public async Task<IActionResult> Login(
        DoctorLoginRequest request,
        CancellationToken cancellationToken)
    {
        var expectedEmail = configuration["DemoDoctor:Email"];
        var expectedPassword = configuration["DemoDoctor:Password"];
        var doctor = await db.Doctors
            .AsNoTracking()
            .FirstOrDefaultAsync(
                candidate => candidate.Name == configuration["DemoDoctor:Name"],
                cancellationToken);

        if (doctor is null ||
            string.IsNullOrEmpty(expectedEmail) ||
            string.IsNullOrEmpty(expectedPassword) ||
            !string.Equals(request.Email, expectedEmail, StringComparison.OrdinalIgnoreCase) ||
            !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(request.Password)),
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(expectedPassword))))
        {
            return Unauthorized(new { message = "Email or password is incorrect." });
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, doctor.Id.ToString()),
            new Claim(ClaimTypes.Name, doctor.Name),
            new Claim(ClaimTypes.Role, "Doctor")
        };

        await HttpContext.SignInAsync(
            "DoctorCookie",
            new ClaimsPrincipal(new ClaimsIdentity(
                claims,
                "DoctorCookie")));

        return Ok(new { doctorName = doctor.Name });
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync("DoctorCookie");
        return Ok(new { message = "Logged out successfully." });
    }

    [HttpGet("session")]
    public async Task<IActionResult> Session()
    {
        var result = await HttpContext.AuthenticateAsync("DoctorCookie");
        var doctorName = result.Succeeded && result.Principal?.IsInRole("Doctor") == true
            ? result.Principal.Identity?.Name
            : null;
        return Ok(new { authenticated = doctorName is not null, doctorName });
    }
}
