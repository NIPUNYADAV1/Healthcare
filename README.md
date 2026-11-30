# Carepoint | Smart Healthcare Appointment Scheduler

A full-stack appointment scheduling demo with an Angular patient portal and an ASP.NET Core Web API. Patients can find clinicians, filter by specialty or location, book an available time, and view their appointment and prescription history. Clinicians sign in separately to accept or cancel appointment requests.

## Requirements

- .NET 10 SDK
- MySQL 8.0+ (the configured account needs permission to create the database if it does not exist)
- Node.js 20.19+ and npm

## Run locally

1. Start the API from the repository root:

   ```powershell
   dotnet run --project backend\Healthcare.Api
   ```

   The MySQL connection string is configured in `backend\Healthcare.Api\appsettings.json`. The API listens at `http://localhost:5097` and creates its tables and demo seed data on first run. This is suitable only for a local demo; do not commit or deploy a real database password in configuration.

2. In a second terminal, install the Angular dependencies and start the frontend:

   ```powershell
   Set-Location frontend
   npm install
   npm start
   ```

   Open `http://localhost:4200`.

3. Configure your Razorpay **Test Mode** credentials using .NET user-secrets (never commit these values):

   ```powershell
   dotnet user-secrets set "Razorpay:KeyId" "<your-test-key-id>" --project backend\Healthcare.Api
   dotnet user-secrets set "Razorpay:KeySecret" "<your-test-key-secret>" --project backend\Healthcare.Api
   ```

   Restart the API, sign in as a patient, select a doctor and a time, then click **Pay ₹500 and book**. Razorpay Checkout opens in Test Mode; successful payments are verified by the API before the appointment is confirmed. Use Razorpay's test payment methods only; test mode does not deduct real money. Test-mode credentials were shared in chat, so rotate them in Razorpay after this demo.

## Demo accounts

| Portal | Email | Password |
|---|---|---|
| Patient | `alex@example.com` | `Carepoint123!` |
| Clinician | `doctor@carepoint.health` | `Carepoint123!` |

These credentials and seeded records are for local demonstration only. Development credentials are in `backend\Healthcare.Api\appsettings.Development.json`; replace them and use a managed identity provider before any deployment.

## What is included

- Live, client-side search and filters for clinician name, specialty, and clinic location.
- Patient account registration and sign-in; passwords are stored as ASP.NET Core Identity password hashes.
- Separate, HTTP-only, strict same-site patient and clinician session cookies.
- Appointment and prescription endpoints scoped to the signed-in patient; clinicians can only manage their own appointments.
- EF Core with MySQL. A test-mode payment must be verified before an available slot is atomically claimed; clinician cancellation releases the slot and requests a test refund.
- Responsive Angular UI with appointment history, prescription history, and clinician scheduling views.

## API overview

| Method | Endpoint | Access |
|---|---|---|
| `GET` | `/api/doctors` | Public |
| `GET` | `/api/doctors/{doctorId}/slots` | Public |
| `POST` | `/api/patient-auth/register` | Public |
| `POST` | `/api/patient-auth/login` | Public |
| `GET` | `/api/patient-auth/session` | Public (authentication status only) |
| `POST` | `/api/patient-auth/logout` | Patient |
| `GET` | `/api/appointments` | Patient |
| `POST` | `/api/appointments/payment-order` | Patient |
| `POST` | `/api/appointments/confirm-payment` | Patient (Razorpay signature verified) |
| `GET` | `/api/prescriptions` | Patient |
| `POST` | `/api/doctor-auth/login` | Public |
| `GET` | `/api/doctor-auth/session` | Public (authentication status only) |
| `POST` | `/api/doctor-auth/logout` | Clinician |
| `GET` | `/api/appointments/doctor` | Clinician |
| `PATCH` | `/api/appointments/{id}/status` | Clinician |

## Production note

This is a hackathon/demo starter, not a medical-records system ready for real patient data. A production deployment needs HTTPS end to end, managed secrets and identity, appropriate CSRF protections and rate limits, audit logging, data-retention controls, encryption and key management, and a reviewed privacy/compliance design. Configure the API CORS origin for the deployed Angular host rather than exposing it broadly.
