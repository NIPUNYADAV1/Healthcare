using Healthcare.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Healthcare.Api.Data;

public sealed class HealthcareDbContext(DbContextOptions<HealthcareDbContext> options)
    : DbContext(options)
{
    public DbSet<Doctor> Doctors => Set<Doctor>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<AppointmentSlot> Slots => Set<AppointmentSlot>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<AppointmentPayment> AppointmentPayments => Set<AppointmentPayment>();
    public DbSet<Prescription> Prescriptions => Set<Prescription>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Doctor>(entity =>
        {
            entity.Property(doctor => doctor.Name).HasMaxLength(160).IsRequired();
            entity.Property(doctor => doctor.Specialty).HasMaxLength(100).IsRequired();
            entity.Property(doctor => doctor.Location).HasMaxLength(160).IsRequired();
            entity.Property(doctor => doctor.Credentials).HasMaxLength(100).IsRequired();
            entity.Property(doctor => doctor.Biography).HasMaxLength(1000).IsRequired();
        });

        modelBuilder.Entity<Patient>()
            .Property(patient => patient.Email)
            .HasMaxLength(320)
            .IsRequired();

        modelBuilder.Entity<Patient>()
            .Property(patient => patient.PasswordHash)
            .HasMaxLength(512)
            .IsRequired();

        modelBuilder.Entity<Patient>()
            .HasIndex(patient => patient.Email)
            .IsUnique();

        modelBuilder.Entity<AppointmentSlot>()
            .HasIndex(slot => new { slot.DoctorId, slot.StartTime })
            .IsUnique();

        modelBuilder.Entity<AppointmentSlot>()
            .Property(slot => slot.IsBooked)
            .IsConcurrencyToken();

        modelBuilder.Entity<Appointment>()
            .HasOne(appointment => appointment.Slot)
            .WithMany()
            .HasForeignKey(appointment => appointment.SlotId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<AppointmentPayment>(entity =>
        {
            entity.HasKey(payment => payment.PaymentOrderId);
            entity.Property(payment => payment.PaymentOrderId)
                .HasColumnName("RazorpayOrderId")
                .HasMaxLength(50);
            entity.Property(payment => payment.Currency).HasMaxLength(3).IsRequired();
            entity.Property(payment => payment.Status).HasMaxLength(32).IsRequired();
            entity.Property(payment => payment.RazorpayPaymentId)
                .HasMaxLength(50);
            entity.HasIndex(payment => payment.RazorpayPaymentId).IsUnique();
            entity.HasIndex(payment => payment.AppointmentId).IsUnique();
        });

        modelBuilder.Entity<Prescription>(entity =>
        {
            entity.Property(prescription => prescription.DoctorName).HasMaxLength(160).IsRequired();
            entity.Property(prescription => prescription.Medication).HasMaxLength(240).IsRequired();
            entity.Property(prescription => prescription.Instructions).HasMaxLength(1000).IsRequired();
            entity.HasOne(prescription => prescription.Patient)
                .WithMany()
                .HasForeignKey(prescription => prescription.PatientId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
