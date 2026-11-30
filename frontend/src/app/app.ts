import { CommonModule } from '@angular/common';
import { Component, computed, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import {
  HealthcareApiService,
  Appointment,
  AppointmentSlot,
  AppointmentPaymentOrder,
  Doctor,
  Prescription,
  RazorpayPaymentResponse,
} from './healthcare-api.service';

interface RazorpayCheckoutOptions {
  key: string;
  amount: number;
  currency: string;
  name: string;
  description: string;
  order_id: string;
  prefill: { name: string; email: string };
  theme: { color: string };
  modal: { ondismiss: () => void };
  handler: (payment: RazorpayPaymentResponse) => void;
}

interface RazorpayFailureResponse {
  error?: { description?: string };
}

declare global {
  interface Window {
    Razorpay?: new (options: RazorpayCheckoutOptions) => {
      open: () => void;
      on: (event: 'payment.failed', handler: (response: RazorpayFailureResponse) => void) => void;
    };
  }
}

@Component({
  selector: 'app-root',
  imports: [CommonModule, FormsModule],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {
  readonly doctors = signal<Doctor[]>([]);
  readonly slots = signal<AppointmentSlot[]>([]);
  readonly patientAppointments = signal<Appointment[]>([]);
  readonly prescriptions = signal<Prescription[]>([]);
  readonly doctorAppointments = signal<Appointment[]>([]);
  readonly patientName = signal('');
  readonly patientEmail = signal('');
  readonly search = signal('');
  readonly specialtyFilter = signal('');
  readonly locationFilter = signal('');
  readonly selectedDoctorId = signal<number | null>(null);
  readonly selectedSlotId = signal<number | null>(null);
  readonly selectedSlot = computed(
    () => this.slots().find((slot) => slot.id === this.selectedSlotId()) ?? null,
  );
  readonly filteredDoctors = computed(() => {
    const query = this.search().trim().toLowerCase();
    return this.doctors().filter((doctor) => {
      const matchesQuery =
        !query ||
        [doctor.name, doctor.specialty, doctor.location, doctor.credentials]
          .some((value) => value.toLowerCase().includes(query));
      const matchesSpecialty =
        !this.specialtyFilter() || doctor.specialty === this.specialtyFilter();
      const matchesLocation =
        !this.locationFilter() || doctor.location === this.locationFilter();
      return matchesQuery && matchesSpecialty && matchesLocation;
    });
  });

  view: 'patient' | 'doctor' = 'patient';
  patientAuthMode: 'login' | 'register' = 'login';
  accountName = '';
  accountEmail = '';
  accountPassword = '';
  doctorEmail = '';
  doctorPassword = '';
  signedInDoctor = '';
  loadingDoctors = true;
  loadingRecords = false;
  booking = false;
  errorMessage = '';
  successMessage = '';
  private razorpayScriptPromise: Promise<void> | null = null;

  constructor(private readonly api: HealthcareApiService) {
    this.api.getDoctors().subscribe({
      next: (doctors) => {
        this.doctors.set(doctors);
        this.loadingDoctors = false;
      },
      error: (error: HttpErrorResponse) => {
        this.loadingDoctors = false;
        this.showError(error, 'Could not load doctors. Is the API running?');
      },
    });

    this.api.getDoctorSession().subscribe({
      next: ({ authenticated, doctorName }) => {
        if (authenticated && doctorName) {
          this.signedInDoctor = doctorName;
          this.loadDoctorAppointments();
        }
      },
    });

    this.api.getPatientSession().subscribe({
      next: ({ authenticated, patientName, patientEmail }) => {
        if (authenticated && patientName && patientEmail) {
          this.patientName.set(patientName);
          this.patientEmail.set(patientEmail);
          this.loadPatientRecords();
        }
      },
    });
  }

  get specialties(): string[] {
    return [...new Set(this.doctors().map((doctor) => doctor.specialty))].sort();
  }

  get locations(): string[] {
    return [...new Set(this.doctors().map((doctor) => doctor.location))].sort();
  }

  showPatientPortal(): void {
    this.view = 'patient';
    if (this.patientName()) {
      this.loadPatientRecords();
    }
  }

  showDoctorPortal(): void {
    this.view = 'doctor';
    if (this.signedInDoctor) {
      this.loadDoctorAppointments();
    }
  }

  get selectedDoctor(): Doctor | undefined {
    return this.doctors().find((doctor) => doctor.id === this.selectedDoctorId());
  }

  initials(name: string): string {
    return name.split(' ').slice(-2).map((part) => part[0]).join('');
  }

  lastName(name: string): string {
    return name.split(' ').slice(-1)[0].replace('.', '');
  }

  selectDoctor(doctor: Doctor): void {
    this.selectedDoctorId.set(doctor.id);
    this.selectedSlotId.set(null);
    this.slots.set([]);
    this.clearMessages();
    this.api.getAvailableSlots(doctor.id).subscribe({
      next: (slots) => this.slots.set(slots),
      error: (error: HttpErrorResponse) =>
        this.showError(error, 'Could not load appointment times. Please try again.'),
    });
  }

  bookAppointment(): void {
    const slot = this.selectedSlot();
    if (!this.patientName()) {
      this.errorMessage = 'Sign in to your patient account before booking.';
      return;
    }
    if (!slot) {
      this.errorMessage = 'Choose an available appointment time to continue.';
      return;
    }

    this.clearMessages();
    this.booking = true;
    this.api.createAppointmentPayment(slot.id).subscribe({
      next: (order) => {
        void this.openPaymentCheckout(order);
      },
      error: (error: HttpErrorResponse) => {
        this.booking = false;
        this.showError(error, 'Could not start the payment. Please try again.');
      },
    });
  }

  private async openPaymentCheckout(order: AppointmentPaymentOrder): Promise<void> {
    try {
      await this.loadRazorpayCheckout();
    } catch (error) {
      this.booking = false;
      this.errorMessage = error instanceof Error
        ? error.message
        : 'Could not load Razorpay Test Mode checkout. Try again.';
      return;
    }

    if (!window.Razorpay) {
      this.booking = false;
      this.errorMessage = 'Razorpay Checkout is unavailable. Please try again.';
      return;
    }

    let checkoutFinished = false;
    try {
      const checkout = new window.Razorpay({
        key: order.keyId,
        amount: order.amount,
        currency: order.currency,
        name: order.name,
        description: order.description,
        order_id: order.orderId,
        prefill: { name: this.patientName(), email: this.patientEmail() },
        theme: { color: '#278267' },
        modal: {
          ondismiss: () => {
            if (!checkoutFinished) {
              this.booking = false;
              this.errorMessage = 'Checkout was closed. No appointment was booked.';
            }
          },
        },
        handler: (payment) => {
          checkoutFinished = true;
          this.api.confirmAppointmentPayment(payment).subscribe({
            next: () => {
              this.booking = false;
              this.loadPatientRecords();
              this.refreshSelectedDoctor();
              this.successMessage = 'Test payment successful. Your appointment is booked.';
            },
            error: (error: HttpErrorResponse) => {
              this.booking = false;
              this.showError(
                error,
                'Payment confirmation failed. Your payment may have succeeded; contact support before trying again.',
              );
            },
          });
        },
      });

      checkout.on('payment.failed', (response) => {
        checkoutFinished = true;
        this.booking = false;
        this.errorMessage = response.error?.description || 'Test payment failed. No appointment was booked.';
      });
      checkout.open();
    } catch {
      this.booking = false;
      this.errorMessage = 'Could not open Razorpay Test Mode checkout. Please try again.';
    }
  }

  private loadRazorpayCheckout(): Promise<void> {
    if (window.Razorpay) {
      return Promise.resolve();
    }

    if (this.razorpayScriptPromise) {
      return this.razorpayScriptPromise;
    }

    this.razorpayScriptPromise = new Promise((resolve, reject) => {
      const script = document.createElement('script');
      script.src = 'https://checkout.razorpay.com/v1/checkout.js';
      script.async = true;
      const timeout = window.setTimeout(() => {
        script.remove();
        this.razorpayScriptPromise = null;
        reject(new Error(
          'Razorpay Checkout did not load within 15 seconds. Check your internet connection and try again.',
        ));
      }, 15_000);
      script.onload = () => {
        window.clearTimeout(timeout);
        if (window.Razorpay) {
          resolve();
          return;
        }

        script.remove();
        this.razorpayScriptPromise = null;
        reject(new Error('Razorpay Checkout loaded incorrectly. Please try again.'));
      };
      script.onerror = () => {
        window.clearTimeout(timeout);
        script.remove();
        this.razorpayScriptPromise = null;
        reject(new Error(
          'Razorpay Checkout could not load. Check your internet connection or content blocker and try again.',
        ));
      };
      document.head.appendChild(script);
    });

    return this.razorpayScriptPromise;
  }

  private refreshSelectedDoctor(): void {
    const doctor = this.selectedDoctor;
    if (doctor) {
      this.selectDoctor(doctor);
    }
  }

  loadPatientRecords(): void {
    if (!this.patientName()) {
      this.patientAppointments.set([]);
      this.prescriptions.set([]);
      return;
    }

    this.loadingRecords = true;
    this.api.getPatientAppointments().subscribe({
      next: (appointments) => {
        this.patientAppointments.set(appointments);
        this.loadingRecords = false;
      },
      error: (error: HttpErrorResponse) => {
        this.loadingRecords = false;
        this.showError(error, 'Could not load your appointments.');
      },
    });
    this.api.getPrescriptions().subscribe({
      next: (prescriptions) => this.prescriptions.set(prescriptions),
      error: (error: HttpErrorResponse) =>
        this.showError(error, 'Could not load your prescription history.'),
    });
  }

  authenticatePatient(): void {
    this.clearMessages();
    const request = this.patientAuthMode === 'register'
      ? this.api.registerPatient(this.accountName.trim(), this.accountEmail.trim(), this.accountPassword)
      : this.api.loginPatient(this.accountEmail.trim(), this.accountPassword);

    request.subscribe({
      next: (account) => {
        this.patientName.set(account.patientName);
        this.patientEmail.set(account.patientEmail);
        this.accountPassword = '';
        this.loadPatientRecords();
        this.successMessage = this.patientAuthMode === 'register'
          ? 'Your account is ready. You can now book appointments.'
          : 'Welcome back. Your care history is ready.';
      },
      error: (error: HttpErrorResponse) =>
        this.showError(error, 'Could not sign in. Check your details and try again.'),
    });
  }

  logoutPatient(): void {
    this.api.logoutPatient().subscribe({
      next: () => {
        this.patientName.set('');
        this.patientEmail.set('');
        this.patientAppointments.set([]);
        this.prescriptions.set([]);
      },
      error: (error: HttpErrorResponse) =>
        this.showError(error, 'Could not sign out. Please try again.'),
    });
  }

  loginDoctor(): void {
    this.clearMessages();
    this.api.loginDoctor(this.doctorEmail.trim(), this.doctorPassword).subscribe({
      next: ({ doctorName }) => {
        this.signedInDoctor = doctorName;
        this.doctorPassword = '';
        this.loadDoctorAppointments();
      },
      error: (error: HttpErrorResponse) =>
        this.showError(error, 'Sign in failed. Check your email and password.'),
    });
  }

  changeAppointmentStatus(appointment: Appointment, status: 'Accepted' | 'Cancelled'): void {
    this.clearMessages();
    this.api.updateAppointmentStatus(appointment.id, status).subscribe({
      next: () => {
        this.successMessage = status === 'Accepted'
          ? 'Appointment accepted.'
          : 'Appointment cancelled and the time is available again.';
        this.loadDoctorAppointments();
      },
      error: (error: HttpErrorResponse) =>
        this.showError(error, 'Could not update this appointment. Please refresh and try again.'),
    });
  }

  logoutDoctor(): void {
    this.clearMessages();
    this.api.logoutDoctor().subscribe({
      next: () => {
        this.signedInDoctor = '';
        this.doctorAppointments.set([]);
      },
      error: (error: HttpErrorResponse) =>
        this.showError(error, 'Could not sign out. Please try again.'),
    });
  }

  private loadDoctorAppointments(): void {
    this.api.getDoctorAppointments().subscribe({
      next: (appointments) => this.doctorAppointments.set(appointments),
      error: (error: HttpErrorResponse) =>
        this.showError(error, 'Could not load the doctor schedule. Please sign in again.'),
    });
  }

  private showError(error: HttpErrorResponse, fallback: string): void {
    const message = error.error?.message;
    this.errorMessage = typeof message === 'string' ? message : fallback;
  }

  private clearMessages(): void {
    this.errorMessage = '';
    this.successMessage = '';
  }
}
