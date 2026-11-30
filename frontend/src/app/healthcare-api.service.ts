import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

export interface Doctor {
  id: number;
  name: string;
  specialty: string;
  location: string;
  credentials: string;
  rating: number;
  experienceYears: number;
  biography: string;
}

export interface AppointmentSlot {
  id: number;
  startTime: string;
}

export interface Appointment {
  id: number;
  patientName: string;
  patientEmail: string;
  doctorId: number;
  doctorName: string;
  slotId: number;
  startTime: string;
  status: string;
}

export interface AppointmentPaymentOrder {
  orderId: string;
  keyId: string;
  amount: number;
  currency: string;
  name: string;
  description: string;
}

export interface RazorpayPaymentResponse {
  razorpay_order_id: string;
  razorpay_payment_id: string;
  razorpay_signature: string;
}

export interface Prescription {
  id: number;
  doctorName: string;
  medication: string;
  instructions: string;
  issuedOn: string;
}

@Injectable({ providedIn: 'root' })
export class HealthcareApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = 'http://localhost:5097/api';

  getDoctors(): Observable<Doctor[]> {
    return this.http.get<Doctor[]>(`${this.baseUrl}/doctors`);
  }

  getAvailableSlots(doctorId: number): Observable<AppointmentSlot[]> {
    return this.http.get<AppointmentSlot[]>(`${this.baseUrl}/doctors/${doctorId}/slots`);
  }

  createAppointmentPayment(slotId: number): Observable<AppointmentPaymentOrder> {
    return this.http.post<AppointmentPaymentOrder>(
      `${this.baseUrl}/appointments/payment-order`,
      { slotId },
      { withCredentials: true },
    );
  }

  confirmAppointmentPayment(payment: RazorpayPaymentResponse): Observable<Appointment> {
    return this.http.post<Appointment>(
      `${this.baseUrl}/appointments/confirm-payment`,
      {
        razorpayOrderId: payment.razorpay_order_id,
        razorpayPaymentId: payment.razorpay_payment_id,
        razorpaySignature: payment.razorpay_signature,
      },
      { withCredentials: true },
    );
  }

  getPatientAppointments(): Observable<Appointment[]> {
    return this.http.get<Appointment[]>(`${this.baseUrl}/appointments`, {
      withCredentials: true,
    });
  }

  getPrescriptions(): Observable<Prescription[]> {
    return this.http.get<Prescription[]>(`${this.baseUrl}/prescriptions`, {
      withCredentials: true,
    });
  }

  registerPatient(name: string, email: string, password: string): Observable<{ patientName: string; patientEmail: string }> {
    return this.http.post<{ patientName: string; patientEmail: string }>(
      `${this.baseUrl}/patient-auth/register`,
      { name, email, password },
      { withCredentials: true },
    );
  }

  loginPatient(email: string, password: string): Observable<{ patientName: string; patientEmail: string }> {
    return this.http.post<{ patientName: string; patientEmail: string }>(
      `${this.baseUrl}/patient-auth/login`,
      { email, password },
      { withCredentials: true },
    );
  }

  getPatientSession(): Observable<{ authenticated: boolean; patientName: string | null; patientEmail: string | null }> {
    return this.http.get<{ authenticated: boolean; patientName: string | null; patientEmail: string | null }>(
      `${this.baseUrl}/patient-auth/session`,
      { withCredentials: true },
    );
  }

  logoutPatient(): Observable<void> {
    return this.http.post<void>(
      `${this.baseUrl}/patient-auth/logout`,
      {},
      { withCredentials: true },
    );
  }

  loginDoctor(email: string, password: string): Observable<{ doctorName: string }> {
    return this.http.post<{ doctorName: string }>(
      `${this.baseUrl}/doctor-auth/login`,
      { email, password },
      { withCredentials: true },
    );
  }

  getDoctorSession(): Observable<{ authenticated: boolean; doctorName: string | null }> {
    return this.http.get<{ authenticated: boolean; doctorName: string | null }>(
      `${this.baseUrl}/doctor-auth/session`,
      { withCredentials: true },
    );
  }

  getDoctorAppointments(): Observable<Appointment[]> {
    return this.http.get<Appointment[]>(`${this.baseUrl}/appointments/doctor`, {
      withCredentials: true,
    });
  }

  updateAppointmentStatus(id: number, status: 'Accepted' | 'Cancelled'): Observable<void> {
    return this.http.patch<void>(
      `${this.baseUrl}/appointments/${id}/status`,
      { status },
      { withCredentials: true },
    );
  }

  logoutDoctor(): Observable<void> {
    return this.http.post<void>(
      `${this.baseUrl}/doctor-auth/logout`,
      {},
      { withCredentials: true },
    );
  }
}
