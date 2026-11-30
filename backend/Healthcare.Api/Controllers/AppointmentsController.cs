using System.Security.Claims;
using Healthcare.Api.Data;
using Healthcare.Api.DTOs;
using Healthcare.Api.Models;
using Healthcare.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Healthcare.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AppointmentsController(
    HealthcareDbContext db,
    IRazorpayPaymentService razorpay,
    ILogger<AppointmentsController> logger) : ControllerBase
{
    private const int AppointmentPricePaise = 50_000;

    [HttpGet]
    [Authorize(Policy = "Patient")]
    public async Task<ActionResult<IReadOnlyList<AppointmentResponse>>> GetPatientAppointments(
        CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var patientId))
        {
            return Unauthorized();
        }

        var appointments = await db.Appointments
            .AsNoTracking()
            .Where(appointment => appointment.PatientId == patientId)
            .OrderByDescending(appointment => appointment.Slot.StartTime)
            .Select(appointment => new AppointmentResponse(
                appointment.Id,
                appointment.Patient.Name,
                appointment.Patient.Email,
                appointment.DoctorId,
                appointment.Doctor.Name,
                appointment.SlotId,
                appointment.Slot.StartTime,
                appointment.Status))
            .ToListAsync(cancellationToken);

        return Ok(appointments);
    }

    /// <summary>Creates a Razorpay Test Mode order for a fixed INR 500 appointment.</summary>
    [HttpPost("payment-order")]
    [Authorize(Policy = "Patient")]
    [ProducesResponseType<AppointmentPaymentOrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AppointmentPaymentOrderResponse>> CreatePaymentOrder(
        CreateAppointmentPaymentRequest request,
        CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var patientId))
        {
            return Unauthorized();
        }

        if (!razorpay.IsConfigured)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                message = "Razorpay test credentials are not configured in the API."
            });
        }

        var slot = await db.Slots
            .AsNoTracking()
            .FirstOrDefaultAsync(
                candidate => candidate.Id == request.SlotId
                    && !candidate.IsBooked
                    && candidate.StartTime > DateTimeOffset.UtcNow,
                cancellationToken);
        if (slot is null)
        {
            return Conflict(new { message = "That appointment time is no longer available." });
        }

        string orderId;
        try
        {
            orderId = await razorpay.CreateOrderAsync(patientId, slot.Id, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            logger.LogError(exception, "Razorpay could not create an appointment payment order.");
            return StatusCode(StatusCodes.Status502BadGateway, new
            {
                message = "Razorpay could not create a test payment order. Check the API logs and try again."
            });
        }

        db.AppointmentPayments.Add(new AppointmentPayment
        {
            PaymentOrderId = orderId,
            PatientId = patientId,
            SlotId = slot.Id,
            Amount = AppointmentPricePaise,
            Currency = "INR",
            Status = "Pending",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);

        return Ok(new AppointmentPaymentOrderResponse(
            orderId,
            razorpay.KeyId,
            AppointmentPricePaise,
            "INR",
            "Carepoint",
            "Appointment booking - INR 500"));
    }

    /// <summary>Verifies the Razorpay signature and captured payment before booking.</summary>
    [HttpPost("confirm-payment")]
    [Authorize(Policy = "Patient")]
    [ProducesResponseType<AppointmentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<ActionResult<AppointmentResponse>> ConfirmPayment(
        VerifyAppointmentPaymentRequest request,
        CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var patientId))
        {
            return Unauthorized();
        }

        var paymentOrder = await db.AppointmentPayments
            .FirstOrDefaultAsync(
                candidate => candidate.PaymentOrderId == request.RazorpayOrderId
                    && candidate.PatientId == patientId,
                cancellationToken);
        if (paymentOrder is null)
        {
            return NotFound();
        }

        if (!razorpay.VerifySignature(
                request.RazorpayOrderId,
                request.RazorpayPaymentId,
                request.RazorpaySignature))
        {
            return BadRequest(new { message = "The payment signature could not be verified." });
        }

        if (paymentOrder.Status == "Paid" && paymentOrder.AppointmentId is int appointmentId)
        {
            var existingAppointment = await GetAppointmentResponseAsync(appointmentId, cancellationToken);
            return existingAppointment is null ? NotFound() : Ok(existingAppointment);
        }

        if (paymentOrder.Status != "Pending")
        {
            return Conflict(new { message = "This payment order can no longer be used." });
        }

        RazorpayPaymentDetails payment;
        try
        {
            payment = await razorpay.CaptureOrGetPaymentAsync(
                request.RazorpayPaymentId,
                cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            logger.LogError(
                exception,
                "Razorpay could not verify or capture payment {PaymentId}.",
                request.RazorpayPaymentId);
            return StatusCode(StatusCodes.Status502BadGateway, new
            {
                message = "Razorpay could not verify your test payment. Please try again."
            });
        }

        if (payment.OrderId != paymentOrder.PaymentOrderId
            || payment.Amount != paymentOrder.Amount
            || payment.Currency != paymentOrder.Currency
            || payment.Status != "captured")
        {
            return BadRequest(new { message = "The payment does not match this appointment order." });
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var processingStarted = await db.AppointmentPayments
            .Where(candidate =>
                candidate.PaymentOrderId == paymentOrder.PaymentOrderId
                && candidate.Status == "Pending")
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(candidate => candidate.Status, "Processing")
                    .SetProperty(candidate => candidate.RazorpayPaymentId, request.RazorpayPaymentId),
                cancellationToken);

        if (processingStarted == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            var currentOrder = await db.AppointmentPayments
                .AsNoTracking()
                .FirstAsync(
                    candidate => candidate.PaymentOrderId == paymentOrder.PaymentOrderId,
                    cancellationToken);
            if (currentOrder.Status == "Paid" && currentOrder.AppointmentId is int existingId)
            {
                var existingAppointment = await GetAppointmentResponseAsync(existingId, cancellationToken);
                return existingAppointment is null ? NotFound() : Ok(existingAppointment);
            }

            return Conflict(new { message = "This payment is already being processed or cannot be used." });
        }

        var slot = await db.Slots
            .Include(candidate => candidate.Doctor)
            .FirstOrDefaultAsync(
                candidate => candidate.Id == paymentOrder.SlotId
                    && candidate.StartTime > DateTimeOffset.UtcNow,
                cancellationToken);
        var claimed = slot is null
            ? 0
            : await db.Slots
                .Where(candidate => candidate.Id == paymentOrder.SlotId && !candidate.IsBooked)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(candidate => candidate.IsBooked, true),
                    cancellationToken);

        if (slot is null || claimed == 0)
        {
            paymentOrder.Status = "RefundRequested";
            paymentOrder.RazorpayPaymentId = request.RazorpayPaymentId;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            try
            {
                await razorpay.RefundPaymentAsync(
                    request.RazorpayPaymentId,
                    paymentOrder.Amount,
                    cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                logger.LogError(
                    exception,
                    "Razorpay could not refund payment {PaymentId}.",
                    request.RazorpayPaymentId);
                return StatusCode(StatusCodes.Status502BadGateway, new
                {
                    message = "The test payment succeeded but the slot was taken. The refund could not be completed; contact support."
                });
            }

            await db.AppointmentPayments
                .Where(candidate => candidate.PaymentOrderId == paymentOrder.PaymentOrderId)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(candidate => candidate.Status, "Refunded"),
                    cancellationToken);
            return Conflict(new
            {
                message = "That appointment time is no longer available. The test payment has been refunded."
            });
        }

        var patient = await db.Patients
            .FirstOrDefaultAsync(candidate => candidate.Id == patientId, cancellationToken);
        if (patient is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Unauthorized();
        }

        var appointment = new Appointment
        {
            Patient = patient,
            DoctorId = slot.DoctorId,
            Doctor = slot.Doctor,
            SlotId = slot.Id,
            Slot = slot,
            Status = "Pending",
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Appointments.Add(appointment);
        paymentOrder.Status = "Paid";
        paymentOrder.RazorpayPaymentId = request.RazorpayPaymentId;

        await db.SaveChangesAsync(cancellationToken);
        paymentOrder.AppointmentId = appointment.Id;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Ok(new AppointmentResponse(
            appointment.Id, patient.Name, patient.Email, slot.DoctorId,
            slot.Doctor.Name, slot.Id, slot.StartTime, appointment.Status));
    }

    [Authorize(Policy = "Doctor")]
    [HttpGet("doctor")]
    public async Task<ActionResult<IReadOnlyList<AppointmentResponse>>> GetDoctorAppointments(
        CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var doctorId))
        {
            return Unauthorized();
        }

        var appointments = await db.Appointments
            .AsNoTracking()
            .Where(appointment => appointment.DoctorId == doctorId)
            .OrderBy(appointment => appointment.Slot.StartTime)
            .Select(appointment => new AppointmentResponse(
                appointment.Id,
                appointment.Patient.Name,
                appointment.Patient.Email,
                appointment.DoctorId,
                appointment.Doctor.Name,
                appointment.SlotId,
                appointment.Slot.StartTime,
                appointment.Status))
            .ToListAsync(cancellationToken);

        return Ok(appointments);
    }

    [Authorize(Policy = "Doctor")]
    [HttpPatch("{appointmentId:int}/status")]
    public async Task<IActionResult> UpdateStatus(
        int appointmentId,
        AppointmentStatusRequest request,
        CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var doctorId))
        {
            return Unauthorized();
        }

        if (request.Status is not ("Accepted" or "Cancelled"))
        {
            return BadRequest(new { message = "Status must be Accepted or Cancelled." });
        }

        var appointment = await db.Appointments
            .Include(candidate => candidate.Slot)
            .FirstOrDefaultAsync(
                candidate => candidate.Id == appointmentId && candidate.DoctorId == doctorId,
                cancellationToken);

        if (appointment is null)
        {
            return NotFound();
        }

        if (appointment.Status == "Cancelled")
        {
            return Conflict(new { message = "A cancelled appointment cannot be changed." });
        }

        if (request.Status == "Cancelled")
        {
            var paymentOrder = await db.AppointmentPayments
                .FirstOrDefaultAsync(
                    candidate => candidate.AppointmentId == appointmentId,
                    cancellationToken);

            if (paymentOrder is not null && paymentOrder.Status is "Paid" or "RefundRequested")
            {
                if (paymentOrder.RazorpayPaymentId is not string paymentId)
                {
                    return Conflict(new { message = "The test payment cannot be refunded. Please contact support." });
                }

                var previousStatus = paymentOrder.Status;
                var refundStarted = await db.AppointmentPayments
                    .Where(candidate =>
                        candidate.PaymentOrderId == paymentOrder.PaymentOrderId
                        && candidate.Status == previousStatus)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(candidate => candidate.Status, "Refunding"),
                        cancellationToken);
                if (refundStarted == 0)
                {
                    return Conflict(new { message = "A refund is already being processed for this appointment." });
                }

                paymentOrder.Status = "Refunding";
                try
                {
                    await razorpay.RefundPaymentAsync(
                        paymentId,
                        paymentOrder.Amount,
                        cancellationToken);
                }
                catch (HttpRequestException exception)
                {
                    logger.LogError(exception, "Razorpay could not refund payment {PaymentId}.", paymentId);
                    await db.AppointmentPayments
                        .Where(candidate =>
                            candidate.PaymentOrderId == paymentOrder.PaymentOrderId
                            && candidate.Status == "Refunding")
                        .ExecuteUpdateAsync(
                            setters => setters.SetProperty(candidate => candidate.Status, "RefundRequested"),
                            cancellationToken);
                    return StatusCode(StatusCodes.Status502BadGateway, new
                    {
                        message = "The test payment refund could not be completed, so the appointment was not cancelled."
                    });
                }

                paymentOrder.Status = "Refunded";
            }
        }

        appointment.Status = request.Status;
        if (request.Status == "Cancelled")
        {
            appointment.Slot.IsBooked = false;
        }

        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private Task<AppointmentResponse?> GetAppointmentResponseAsync(
        int appointmentId,
        CancellationToken cancellationToken) =>
        db.Appointments
            .AsNoTracking()
            .Where(appointment => appointment.Id == appointmentId)
            .Select(appointment => new AppointmentResponse(
                appointment.Id,
                appointment.Patient.Name,
                appointment.Patient.Email,
                appointment.DoctorId,
                appointment.Doctor.Name,
                appointment.SlotId,
                appointment.Slot.StartTime,
                appointment.Status))
            .FirstOrDefaultAsync(cancellationToken);
}
