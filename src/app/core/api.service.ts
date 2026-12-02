import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  Course, CourseRequest, Department, Enrollment, Instructor, PagedResult, Program, RequisiteType, Section,
  Semester, Student, StudentDetails, StudentRequest,
} from './models';

export const API = '/api/v1';

/** Builds query parameters, leaving out empty values. */
export function query(values: Record<string, string | number | boolean | null | undefined>): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(values)) {
    if (value !== null && value !== undefined && value !== '') params = params.set(key, String(value));
  }
  return params;
}

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  // Catalog
  departments(): Observable<Department[]> {
    return this.http.get<Department[]>(`${API}/departments`);
  }

  programs(): Observable<Program[]> {
    return this.http.get<Program[]>(`${API}/programs`);
  }

  courses(filter: { search?: string; departmentId?: number | null; isActive?: boolean | null; page: number; pageSize: number }): Observable<PagedResult<Course>> {
    return this.http.get<PagedResult<Course>>(`${API}/courses`, { params: query(filter) });
  }

  course(id: number): Observable<Course> {
    return this.http.get<Course>(`${API}/courses/${id}`);
  }

  createCourse(request: CourseRequest): Observable<Course> {
    return this.http.post<Course>(`${API}/courses`, request);
  }

  updateCourse(id: number, request: CourseRequest): Observable<Course> {
    return this.http.put<Course>(`${API}/courses/${id}`, request);
  }

  deleteCourse(id: number): Observable<void> {
    return this.http.delete<void>(`${API}/courses/${id}`);
  }

  addRequisite(courseId: number, requiredCourseId: number, type: RequisiteType): Observable<Course> {
    return this.http.post<Course>(`${API}/courses/${courseId}/requisites`, { requiredCourseId, type });
  }

  removeRequisite(courseId: number, requiredCourseId: number): Observable<void> {
    return this.http.delete<void>(`${API}/courses/${courseId}/requisites/${requiredCourseId}`);
  }

  // People
  students(filter: { search?: string; programId?: number | null; status?: string | null; standing?: string | null; page: number; pageSize: number }): Observable<PagedResult<Student>> {
    return this.http.get<PagedResult<Student>>(`${API}/students`, { params: query(filter) });
  }

  student(id: number): Observable<StudentDetails> {
    return this.http.get<StudentDetails>(`${API}/students/${id}`);
  }

  createStudent(request: StudentRequest): Observable<Student> {
    return this.http.post<Student>(`${API}/students`, request);
  }

  updateStudent(id: number, request: StudentRequest): Observable<Student> {
    return this.http.put<Student>(`${API}/students/${id}`, request);
  }

  deleteStudent(id: number): Observable<void> {
    return this.http.delete<void>(`${API}/students/${id}`);
  }

  instructors(pageSize = 100): Observable<PagedResult<Instructor>> {
    return this.http.get<PagedResult<Instructor>>(`${API}/instructors`, { params: query({ page: 1, pageSize }) });
  }

  // Scheduling and registration
  semesters(): Observable<Semester[]> {
    return this.http.get<Semester[]>(`${API}/semesters`);
  }

  currentSemester(): Observable<Semester> {
    return this.http.get<Semester>(`${API}/semesters/current`);
  }

  sections(filter: { semesterId?: number | null; search?: string; page: number; pageSize: number }): Observable<PagedResult<Section>> {
    return this.http.get<PagedResult<Section>>(`${API}/sections`, { params: query(filter) });
  }

  pendingApprovals(pageSize = 50): Observable<PagedResult<Enrollment>> {
    return this.http.get<PagedResult<Enrollment>>(`${API}/enrollments/pending-approval`, { params: query({ page: 1, pageSize }) });
  }

  publishGrades(sectionId: number): Observable<unknown> {
    return this.http.post(`${API}/sections/${sectionId}/grades/publish`, null);
  }
}
