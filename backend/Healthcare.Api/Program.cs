
using Healthcare.Api.Data;
using Healthcare.Api.Models;
using Healthcare.Api.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Pomelo.EntityFrameworkCore.MySql.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

builder.Services.AddHttpClient<
    IRazorpayPaymentService,
    RazorpayPaymentService>();

// Database configuration
var connectionString =
    builder.Configuration.GetConnectionString("HealthCare");

var initializeDatabase =
    builder.Configuration.GetValue<bool>(
        "Database:InitializeOnStartup", true);

// A connection string is required only when database initialization is enabled.
if (initializeDatabase && string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Configure the database connection with ConnectionStrings:HealthCare.");
}

builder.Services.AddDbContext<HealthcareDbContext>(options =>
{
    if (!string.IsNullOrWhiteSpace(connectionString))
    {
        options.UseMySql(
            connectionString,
            new MySqlServerVersion(new Version(8, 0, 0)));
    }
});

// CORS configuration
builder.Services.AddCors(options =>
    options.AddPolicy("Angular", policy =>
        policy.WithOrigins(
                "http://localhost:4200",
                "https://healthcare-frontend-one-pi.vercel.app"
            )
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()
    )
);

// Cookie authentication
builder.Services
    .AddAuthentication("PatientCookie")
    .AddCookie("PatientCookie", options =>
    {
        ConfigureSessionCookie(
            options,
            "healthcare.patient",
            builder.Environment);
    })
    .AddCookie("DoctorCookie", options =>
    {
        ConfigureSessionCookie(
            options,
            "healthcare.doctor",
            builder.Environment);
    });

// Authorization policies
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Patient", policy =>
        policy.AddAuthenticationSchemes("PatientCookie")
            .RequireAuthenticatedUser()
            .RequireRole("Patient"));

    options.AddPolicy("Doctor", policy =>
        policy.AddAuthenticationSchemes("DoctorCookie")
            .RequireAuthenticatedUser()
            .RequireRole("Doctor"));
});

// Cookie configuration
static void ConfigureSessionCookie(
    CookieAuthenticationOptions options,
    string cookieName,
    IWebHostEnvironment environment)
{
    options.Cookie.Name = cookieName;
    options.Cookie.HttpOnly = true;

    options.Cookie.SameSite = SameSiteMode.Strict;

    options.Cookie.SecurePolicy = environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;

    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;

    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode =
            StatusCodes.Status401Unauthorized;

        return Task.CompletedTask;
    };

    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode =
            StatusCodes.Status403Forbidden;

        return Task.CompletedTask;
    };
}

var app = builder.Build();

// OpenAPI only in development
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Middleware
app.UseCors("Angular");

app.UseAuthentication();
app.UseAuthorization();

// Health check endpoint
app.MapGet("/", () =>
    Results.Ok("Healthcare API is running successfully"));

// API controllers
app.MapControllers();

// Database initialization
if (initializeDatabase)
{
    await using var scope = app.Services.CreateAsyncScope();

    var db = scope.ServiceProvider
        .GetRequiredService<HealthcareDbContext>();

    await db.Database.EnsureCreatedAsync();

    // Create AppointmentPayments table
    await db.Database.ExecuteSqlRawAsync(
        """
        CREATE TABLE IF NOT EXISTS AppointmentPayments (
            RazorpayOrderId varchar(50) NOT NULL,
            PatientId int NOT NULL,
            SlotId int NOT NULL,
            Amount int NOT NULL,
            Currency varchar(3) NOT NULL,
            Status varchar(32) NOT NULL,
            RazorpayPaymentId varchar(50) NULL,
            AppointmentId int NULL,
            CreatedAt datetime(6) NOT NULL,
            PRIMARY KEY (RazorpayOrderId),
            UNIQUE INDEX IX_AppointmentPayments_RazorpayPaymentId (RazorpayPaymentId),
            UNIQUE INDEX IX_AppointmentPayments_AppointmentId (AppointmentId)
        );
        """);

    // Seed initial data
    await SeedData.InitializeAsync(db, app.Configuration);
}

app.Run();


// Database seed class
internal static class SeedData
{
    public static async Task InitializeAsync(
        HealthcareDbContext db,
        IConfiguration configuration)
    {
        if (!await db.Doctors.AnyAsync())
        {
            db.Doctors.AddRange(
                new Doctor
                {
                    Name = "Dr. Maya Chen",
                    Specialty = "Cardiology",
                    Location = "Downtown Clinic",
                    Credentials = "MD, FACC",
                    Rating = 4.9m,
                    ExperienceYears = 12,
                    Biography = "Compassionate heart care with a focus on prevention and long-term wellness."
                },
                new Doctor
                {
                    Name = "Dr. Arjun Mehta",
                    Specialty = "Dermatology",
                    Location = "Northside Medical",
                    Credentials = "MD, FAAD",
                    Rating = 4.8m,
                    ExperienceYears = 9,
                    Biography = "Helping patients feel confident in their skin through evidence-based care."
                },
                new Doctor
                {
                    Name = "Dr. Elena Brooks",
                    Specialty = "Family Medicine",
                    Location = "Downtown Clinic",
                    Credentials = "MD",
                    Rating = 4.9m,
                    ExperienceYears = 15,
                    Biography = "Whole-person primary care for every stage of life."
                },
                new Doctor
                {
                    Name = "Dr. Noah Williams",
                    Specialty = "Orthopedics",
                    Location = "Westside Health",
                    Credentials = "MD, FAAOS",
                    Rating = 4.7m,
                    ExperienceYears = 11,
                    Biography = "Personalized treatment plans to help you move comfortably again."
                });

            await db.SaveChangesAsync();
        }

        if (!await db.Slots.AnyAsync())
        {
            var doctors = await db.Doctors.ToListAsync();

            var slots = new List<AppointmentSlot>();

            var firstDay = DateTimeOffset.UtcNow.Date.AddDays(1);

            for (var day = 0; day < 14; day++)
            {
                var date = firstDay.AddDays(day);

                if (date.DayOfWeek is DayOfWeek.Saturday
                    or DayOfWeek.Sunday)
                {
                    continue;
                }

                foreach (var doctor in doctors)
                {
                    foreach (var hour in new[] { 9, 10, 11, 13, 14 })
                    {
                        slots.Add(new AppointmentSlot
                        {
                            DoctorId = doctor.Id,
                            Doctor = doctor,
                            StartTime = date.AddHours(hour)
                        });
                    }
                }
            }

            db.Slots.AddRange(slots);

            await db.SaveChangesAsync();
        }

        if (!await db.Prescriptions.AnyAsync())
        {
            var demoEmail = configuration["DemoPatient:Email"]
                ?.Trim()
                .ToLowerInvariant();

            if (string.IsNullOrEmpty(demoEmail))
            {
                return;
            }

            var patient = await db.Patients
                .FirstOrDefaultAsync(
                    candidate => candidate.Email == demoEmail);

            if (patient is null)
            {
                patient = new Patient
                {
                    Name = configuration["DemoPatient:Name"]
                        ?? "Alex Morgan",

                    Email = demoEmail,

                    PasswordHash = string.Empty
                };

                patient.PasswordHash =
                    new PasswordHasher<Patient>().HashPassword(
                        patient,
                        configuration["DemoPatient:Password"]
                        ?? throw new InvalidOperationException(
                            "DemoPatient:Password must be configured to seed the demo account."));

                db.Patients.Add(patient);

                await db.SaveChangesAsync();
            }

            db.Prescriptions.AddRange(
                new Prescription
                {
                    PatientId = patient.Id,
                    Patient = patient,
                    DoctorName = "Dr. Maya Chen",
                    Medication = "Atorvastatin 10 mg",
                    Instructions = "Take one tablet by mouth once daily in the evening.",
                    IssuedOn = DateOnly.FromDateTime(
                        DateTime.UtcNow.AddDays(-12))
                },
                new Prescription
                {
                    PatientId = patient.Id,
                    Patient = patient,
                    DoctorName = "Dr. Elena Brooks",
                    Medication = "Vitamin D3 1000 IU",
                    Instructions = "Take one capsule by mouth once daily with food.",
                    IssuedOn = DateOnly.FromDateTime(
                        DateTime.UtcNow.AddDays(-45))
                });

            await db.SaveChangesAsync();
        }
    }
}
