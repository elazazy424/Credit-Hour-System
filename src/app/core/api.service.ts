import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, forkJoin, map, of, switchMap } from 'rxjs';
import {
  AppNotification, AvailableSection, DegreeAudit, EnrollOutcome, Enrollment, Hold, PagedResult, RegistrationSummary, Semester,
  StudentDetails, TimetableEntry, Transcript, WaitlistEntry, CourseInfo } from './models';

export const API = '/api/v1';

/** Builds query parameters, leaving out empty values. */
export function query(values: Record<string, string | number | boolean | null | undefined>): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(values)) {
    if (value !== null && value !== undefined && value !== '') params = params.set(key, String(value));
  }
  return params;
}

/** Loads every page of a paged list. */
export function allPages<T>(load: (page: number) => Observable<PagedResult<T>>): Observable<T[]> {
  return load(1).pipe(
    switchMap((first) => {
      const pages = Math.ceil(first.totalCount / first.pageSize);
      if (pages <= 1) return of(first.items);
      const rest = Array.from({ length: pages - 1 }, (_, i) => load(i + 2).pipe(map((r) => r.items)));
      return forkJoin(rest).pipe(map((more) => first.items.concat(...more)));
    }),
  );
}

/** The student portal's API calls. The API only lets a student reach their own record. */
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  // Semesters
  semesters(): Observable<Semester[]> {
    return this.http.get<Semester[]>(`${API}/semesters`);
  }

  currentSemester(): Observable<Semester> {
    return this.http.get<Semester>(`${API}/semesters/current`);
  }

  // Profile and holds
  me(): Observable<StudentDetails> {
    return this.http.get<StudentDetails>(`${API}/students/me`);
  }

  holds(studentId: number): Observable<Hold[]> {
    return this.http.get<Hold[]>(`${API}/students/${studentId}/holds`, { params: query({ activeOnly: true }) });
  }

  // Registration
  registration(studentId: number, semesterId: number): Observable<RegistrationSummary> {
    return this.http.get<RegistrationSummary>(`${API}/students/${studentId}/registration/${semesterId}`);
  }

  course(courseId: number): Observable<CourseInfo> {
    return this.http.get<CourseInfo>(`${API}/courses/${courseId}`);
  }

  availableSections(studentId: number, semesterId: number): Observable<AvailableSection[]> {
    return this.http.get<AvailableSection[]>(`${API}/students/${studentId}/available-sections/${semesterId}`);
  }

  enroll(studentId: number, sectionId: number, isRetake = false): Observable<EnrollOutcome> {
    return this.http.post<EnrollOutcome>(`${API}/students/${studentId}/enrollments`, { sectionId, isRetake });
  }

  drop(studentId: number, enrollmentId: number): Observable<Enrollment> {
    return this.http.delete<Enrollment>(`${API}/students/${studentId}/enrollments/${enrollmentId}`);
  }

  waitlist(studentId: number): Observable<WaitlistEntry[]> {
    return this.http.get<WaitlistEntry[]>(`${API}/students/${studentId}/waitlist`);
  }

  joinWaitlist(studentId: number, sectionId: number): Observable<WaitlistEntry> {
    return this.http.post<WaitlistEntry>(`${API}/students/${studentId}/waitlist/${sectionId}`, null);
  }

  leaveWaitlist(studentId: number, entryId: number): Observable<void> {
    return this.http.delete<void>(`${API}/students/${studentId}/waitlist/entries/${entryId}`);
  }

  timetable(studentId: number, semesterId: number): Observable<TimetableEntry[]> {
    return this.http.get<TimetableEntry[]>(`${API}/students/${studentId}/timetable/${semesterId}`);
  }

  // Records
  transcript(studentId: number): Observable<Transcript> {
    return this.http.get<Transcript>(`${API}/students/${studentId}/transcript`);
  }

  degreeAudit(studentId: number): Observable<DegreeAudit> {
    return this.http.get<DegreeAudit>(`${API}/students/${studentId}/degree-audit`);
  }

  /** PDFs need the access token, so they are fetched as files rather than opened by link. */
  transcriptPdf(studentId: number): Observable<Blob> {
    return this.http.get(`${API}/students/${studentId}/transcript.pdf`, { responseType: 'blob' });
  }

  enrollmentCertificate(studentId: number, semesterId: number): Observable<Blob> {
    return this.http.get(`${API}/students/${studentId}/enrollment-certificate/${semesterId}`, { responseType: 'blob' });
  }

  // Notifications
  notifications(unreadOnly = false): Observable<AppNotification[]> {
    return this.http.get<AppNotification[]>(`${API}/notifications`, { params: query({ unreadOnly }) });
  }

  markRead(id: number): Observable<void> {
    return this.http.post<void>(`${API}/notifications/${id}/read`, null);
  }
}
