import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, forkJoin, map, of, switchMap } from 'rxjs';
import {
  AppNotification, AttendanceEntry, Course, Department, Enrollment, GradeInput, GradeSheet, Instructor, PagedResult, Section, Semester,
  Student, TimetableEntry,
} from './models';

export const API = '/api/v1';
/** The API's largest page. */
const PAGE = 100;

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

/**
 * The teaching staff portal's API calls. The API checks each section: an instructor reaches only the sections
 * they teach, advisees they advise, and (as department head) their department's grade sheets.
 */
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  semesters(): Observable<Semester[]> {
    return this.http.get<Semester[]>(`${API}/semesters`);
  }

  currentSemester(): Observable<Semester> {
    return this.http.get<Semester>(`${API}/semesters/current`);
  }

  instructor(id: number): Observable<Instructor> {
    return this.http.get<Instructor>(`${API}/instructors/${id}`);
  }

  departments(): Observable<Department[]> {
    return this.http.get<Department[]>(`${API}/departments`);
  }

  departmentCourses(departmentId: number): Observable<Course[]> {
    return allPages((page) =>
      this.http.get<PagedResult<Course>>(`${API}/courses`, { params: query({ departmentId, page, pageSize: PAGE }) }),
    );
  }

  /** Sections of a semester, optionally only those an instructor teaches. */
  sections(semesterId: number, instructorId?: number): Observable<Section[]> {
    return allPages((page) =>
      this.http.get<PagedResult<Section>>(`${API}/sections`, { params: query({ semesterId, instructorId, page, pageSize: PAGE }) }),
    );
  }

  section(id: number): Observable<Section> {
    return this.http.get<Section>(`${API}/sections/${id}`);
  }

  roster(sectionId: number): Observable<Enrollment[]> {
    return this.http.get<Enrollment[]>(`${API}/sections/${sectionId}/roster`);
  }

  attendance(sectionId: number): Observable<AttendanceEntry[]> {
    return this.http.get<AttendanceEntry[]>(`${API}/sections/${sectionId}/attendance`);
  }

  /** Replaces the absences of one week with the given students. */
  saveAttendance(sectionId: number, week: number, absentEnrollmentIds: number[]): Observable<AttendanceEntry[]> {
    return this.http.put<AttendanceEntry[]>(`${API}/sections/${sectionId}/attendance`, { week, absentEnrollmentIds });
  }

  grades(sectionId: number): Observable<GradeSheet> {
    return this.http.get<GradeSheet>(`${API}/sections/${sectionId}/grades`);
  }

  saveGrades(sectionId: number, grades: GradeInput[]): Observable<GradeSheet> {
    return this.http.put<GradeSheet>(`${API}/sections/${sectionId}/grades`, { grades });
  }

  /** Sends the draft to the department head. Teaching assistants get 403. */
  submitGrades(sectionId: number): Observable<GradeSheet> {
    return this.http.post<GradeSheet>(`${API}/sections/${sectionId}/grades/submit`, null);
  }

  approveGrades(sectionId: number): Observable<GradeSheet> {
    return this.http.post<GradeSheet>(`${API}/sections/${sectionId}/grades/approve`, null);
  }

  returnGrades(sectionId: number, comment: string): Observable<GradeSheet> {
    return this.http.post<GradeSheet>(`${API}/sections/${sectionId}/grades/return`, { comment });
  }

  timetable(instructorId: number, semesterId: number): Observable<TimetableEntry[]> {
    return this.http.get<TimetableEntry[]>(`${API}/instructors/${instructorId}/timetable/${semesterId}`);
  }

  advisees(instructorId: number): Observable<Student[]> {
    return allPages((page) =>
      this.http.get<PagedResult<Student>>(`${API}/instructors/${instructorId}/advisees`, { params: query({ page, pageSize: PAGE }) }),
    );
  }

  /** Registrations of the instructor's advisees waiting for approval. */
  pendingApprovals(): Observable<Enrollment[]> {
    return allPages((page) =>
      this.http.get<PagedResult<Enrollment>>(`${API}/enrollments/pending-approval`, { params: query({ page, pageSize: PAGE }) }),
    );
  }

  decide(enrollmentId: number, approve: boolean, comment: string | null): Observable<Enrollment> {
    return this.http.post<Enrollment>(`${API}/enrollments/${enrollmentId}/decision`, { approve, comment });
  }

  notifications(unreadOnly = false): Observable<AppNotification[]> {
    return this.http.get<AppNotification[]>(`${API}/notifications`, { params: query({ unreadOnly }) });
  }

  markRead(id: number): Observable<void> {
    return this.http.post<void>(`${API}/notifications/${id}/read`, null);
  }
}
