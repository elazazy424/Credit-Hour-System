import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, forkJoin, map, of, switchMap } from 'rxjs';
import {
  AssignUserRequest, AuditEntry, Course, CourseRequest, Department, DepartmentRequest, Enrollment, Faculty, FacultyRequest,
  GradeCorrectionRequest, GradeEntry, GradeSheet, Instructor, InstructorRequest, Meeting, MeetingRequest, PagedResult, Program,
  ProgramRequest, RegisterRequest, RequisiteType, Room, RoomRequest, Section, SectionRequest, Semester, SemesterRequest, Student,
  StudentDetails, StudentRequest, StudyPlanCourse, StudyPlanCourseRequest, UserInfo, LateWithdrawalRequest, PrerequisiteWaiver,
  PrerequisiteWaiverRequest, SemesterDecisionRequest, SemesterWithdrawalRequest, Suspension, MissedFinalRequest, MakeupFinalRequest,
  NonRegistrationWarning, MinimumLoadException, UnderMinimumLoad, TransferCredit, TransferCreditRequest, RankingEntry, RequirementGroup, RequirementGroupRequest, SectionSettings,
} from './models';

export const API = '/api/v1';

/** The API's largest page. */
export const MAX_PAGE_SIZE = 100;

/** Builds query parameters, leaving out empty values. */
export function query(values: Record<string, string | number | boolean | null | undefined>): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(values)) {
    if (value !== null && value !== undefined && value !== '') params = params.set(key, String(value));
  }
  return params;
}

/** Loads every page of a paged list (for pick lists and the timetable). */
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

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  // Faculties
  faculties(): Observable<Faculty[]> {
    return this.http.get<Faculty[]>(`${API}/faculties`);
  }

  createFaculty(request: FacultyRequest): Observable<Faculty> {
    return this.http.post<Faculty>(`${API}/faculties`, request);
  }

  updateFaculty(id: number, request: FacultyRequest): Observable<Faculty> {
    return this.http.put<Faculty>(`${API}/faculties/${id}`, request);
  }

  deleteFaculty(id: number): Observable<void> {
    return this.http.delete<void>(`${API}/faculties/${id}`);
  }

  // Departments
  departments(facultyId?: number | null): Observable<Department[]> {
    return this.http.get<Department[]>(`${API}/departments`, { params: query({ facultyId }) });
  }

  createDepartment(request: DepartmentRequest): Observable<Department> {
    return this.http.post<Department>(`${API}/departments`, request);
  }

  updateDepartment(id: number, request: DepartmentRequest): Observable<Department> {
    return this.http.put<Department>(`${API}/departments/${id}`, request);
  }

  deleteDepartment(id: number): Observable<void> {
    return this.http.delete<void>(`${API}/departments/${id}`);
  }

  // Programs and study plans
  programs(departmentId?: number | null): Observable<Program[]> {
    return this.http.get<Program[]>(`${API}/programs`, { params: query({ departmentId }) });
  }

  createProgram(request: ProgramRequest): Observable<Program> {
    return this.http.post<Program>(`${API}/programs`, request);
  }

  updateProgram(id: number, request: ProgramRequest): Observable<Program> {
    return this.http.put<Program>(`${API}/programs/${id}`, request);
  }

  deleteProgram(id: number): Observable<void> {
    return this.http.delete<void>(`${API}/programs/${id}`);
  }

  studyPlan(programId: number): Observable<StudyPlanCourse[]> {
    return this.http.get<StudyPlanCourse[]>(`${API}/programs/${programId}/study-plan`);
  }

  setStudyPlanCourse(programId: number, request: StudyPlanCourseRequest): Observable<void> {
    return this.http.put<void>(`${API}/programs/${programId}/study-plan`, request);
  }

  removeStudyPlanCourse(programId: number, courseId: number): Observable<void> {
    return this.http.delete<void>(`${API}/programs/${programId}/study-plan/${courseId}`);
  }

  requirementGroups(programId: number): Observable<RequirementGroup[]> {
    return this.http.get<RequirementGroup[]>(`${API}/programs/${programId}/requirement-groups`);
  }

  createRequirementGroup(programId: number, request: RequirementGroupRequest): Observable<RequirementGroup> {
    return this.http.post<RequirementGroup>(`${API}/programs/${programId}/requirement-groups`, request);
  }

  updateRequirementGroup(programId: number, groupId: number, request: RequirementGroupRequest): Observable<RequirementGroup> {
    return this.http.put<RequirementGroup>(`${API}/programs/${programId}/requirement-groups/${groupId}`, request);
  }

  deleteRequirementGroup(programId: number, groupId: number): Observable<void> {
    return this.http.delete<void>(`${API}/programs/${programId}/requirement-groups/${groupId}`);
  }

  // Courses
  courses(filter: { search?: string; departmentId?: number | null; isActive?: boolean | null; page: number; pageSize: number }): Observable<PagedResult<Course>> {
    return this.http.get<PagedResult<Course>>(`${API}/courses`, { params: query(filter) });
  }

  allCourses(): Observable<Course[]> {
    return allPages((page) => this.courses({ page, pageSize: MAX_PAGE_SIZE }));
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

  // Students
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

  // Instructors
  instructors(filter: { departmentId?: number | null; search?: string; page: number; pageSize: number }): Observable<PagedResult<Instructor>> {
    return this.http.get<PagedResult<Instructor>>(`${API}/instructors`, { params: query(filter) });
  }

  allInstructors(): Observable<Instructor[]> {
    return allPages((page) => this.instructors({ page, pageSize: MAX_PAGE_SIZE }));
  }

  instructor(id: number): Observable<Instructor> {
    return this.http.get<Instructor>(`${API}/instructors/${id}`);
  }

  createInstructor(request: InstructorRequest): Observable<Instructor> {
    return this.http.post<Instructor>(`${API}/instructors`, request);
  }

  updateInstructor(id: number, request: InstructorRequest): Observable<Instructor> {
    return this.http.put<Instructor>(`${API}/instructors/${id}`, request);
  }

  deleteInstructor(id: number): Observable<void> {
    return this.http.delete<void>(`${API}/instructors/${id}`);
  }

  // Semesters and rooms
  semesters(): Observable<Semester[]> {
    return this.http.get<Semester[]>(`${API}/semesters`);
  }

  currentSemester(): Observable<Semester> {
    return this.http.get<Semester>(`${API}/semesters/current`);
  }

  createSemester(request: SemesterRequest): Observable<Semester> {
    return this.http.post<Semester>(`${API}/semesters`, request);
  }

  updateSemester(id: number, request: SemesterRequest): Observable<Semester> {
    return this.http.put<Semester>(`${API}/semesters/${id}`, request);
  }

  rooms(): Observable<Room[]> {
    return this.http.get<Room[]>(`${API}/rooms`);
  }

  createRoom(request: RoomRequest): Observable<Room> {
    return this.http.post<Room>(`${API}/rooms`, request);
  }

  updateRoom(id: number, request: RoomRequest): Observable<Room> {
    return this.http.put<Room>(`${API}/rooms/${id}`, request);
  }

  deleteRoom(id: number): Observable<void> {
    return this.http.delete<void>(`${API}/rooms/${id}`);
  }

  // Sections
  sections(filter: { semesterId?: number | null; courseId?: number | null; instructorId?: number | null; search?: string; page: number; pageSize: number }): Observable<PagedResult<Section>> {
    return this.http.get<PagedResult<Section>>(`${API}/sections`, { params: query(filter) });
  }

  allSections(semesterId: number): Observable<Section[]> {
    return allPages((page) => this.sections({ semesterId, page, pageSize: MAX_PAGE_SIZE }));
  }

  section(id: number): Observable<Section> {
    return this.http.get<Section>(`${API}/sections/${id}`);
  }

  createSection(request: SectionRequest): Observable<Section> {
    return this.http.post<Section>(`${API}/sections`, request);
  }

  updateSection(id: number, request: { code: string; capacity: number } & SectionSettings): Observable<Section> {
    return this.http.put<Section>(`${API}/sections/${id}`, request);
  }

  deleteSection(id: number): Observable<void> {
    return this.http.delete<void>(`${API}/sections/${id}`);
  }

  addMeeting(sectionId: number, request: MeetingRequest): Observable<Meeting> {
    return this.http.post<Meeting>(`${API}/sections/${sectionId}/meetings`, request);
  }

  removeMeeting(sectionId: number, meetingId: number): Observable<void> {
    return this.http.delete<void>(`${API}/sections/${sectionId}/meetings/${meetingId}`);
  }

  roster(sectionId: number): Observable<Enrollment[]> {
    return this.http.get<Enrollment[]>(`${API}/sections/${sectionId}/roster`);
  }

  // Registration and grades
  pendingApprovals(pageSize = 50): Observable<PagedResult<Enrollment>> {
    return this.http.get<PagedResult<Enrollment>>(`${API}/enrollments/pending-approval`, { params: query({ page: 1, pageSize }) });
  }

  gradeSheet(sectionId: number): Observable<GradeSheet> {
    return this.http.get<GradeSheet>(`${API}/sections/${sectionId}/grades`);
  }

  publishGrades(sectionId: number): Observable<GradeSheet> {
    return this.http.post<GradeSheet>(`${API}/sections/${sectionId}/grades/publish`, null);
  }

  returnGrades(sectionId: number, comment: string): Observable<GradeSheet> {
    return this.http.post<GradeSheet>(`${API}/sections/${sectionId}/grades/return`, { comment });
  }

  correctGrade(enrollmentId: number, request: GradeCorrectionRequest): Observable<GradeEntry> {
    return this.http.put<GradeEntry>(`${API}/enrollments/${enrollmentId}/grade-correction`, request);
  }

  // Board decisions (registrar)
  studentEnrollments(studentId: number): Observable<Enrollment[]> {
    return allPages((page) =>
      this.http.get<PagedResult<Enrollment>>(`${API}/students/${studentId}/enrollments`, { params: query({ page, pageSize: MAX_PAGE_SIZE }) }),
    );
  }

  lateWithdrawal(enrollmentId: number, request: LateWithdrawalRequest): Observable<Enrollment> {
    return this.http.post<Enrollment>(`${API}/enrollments/${enrollmentId}/late-withdrawal`, request);
  }

  excuseAbsence(enrollmentId: number, reason: string): Observable<GradeEntry> {
    return this.http.post<GradeEntry>(`${API}/enrollments/${enrollmentId}/absence-excuse`, { reason });
  }

  semesterWithdrawal(studentId: number, request: SemesterWithdrawalRequest): Observable<Enrollment[]> {
    return this.http.post<Enrollment[]>(`${API}/students/${studentId}/semester-withdrawal`, request);
  }

  waivers(studentId: number): Observable<PrerequisiteWaiver[]> {
    return this.http.get<PrerequisiteWaiver[]>(`${API}/students/${studentId}/prerequisite-waivers`);
  }

  grantWaiver(studentId: number, request: PrerequisiteWaiverRequest): Observable<PrerequisiteWaiver> {
    return this.http.post<PrerequisiteWaiver>(`${API}/students/${studentId}/prerequisite-waivers`, request);
  }

  revokeWaiver(studentId: number, waiverId: number): Observable<void> {
    return this.http.delete<void>(`${API}/students/${studentId}/prerequisite-waivers/${waiverId}`);
  }

  suspensions(studentId: number): Observable<Suspension[]> {
    return this.http.get<Suspension[]>(`${API}/students/${studentId}/suspensions`);
  }

  suspend(studentId: number, request: SemesterDecisionRequest): Observable<Suspension> {
    return this.http.post<Suspension>(`${API}/students/${studentId}/suspensions`, request);
  }

  cancelSuspension(studentId: number, suspensionId: number): Observable<void> {
    return this.http.delete<void>(`${API}/students/${studentId}/suspensions/${suspensionId}`);
  }

  finalChance(studentId: number, request: SemesterDecisionRequest): Observable<Student> {
    return this.http.post<Student>(`${API}/students/${studentId}/final-chance`, request);
  }

  missedFinal(enrollmentId: number, request: MissedFinalRequest): Observable<GradeEntry> {
    return this.http.post<GradeEntry>(`${API}/enrollments/${enrollmentId}/missed-final`, request);
  }

  makeupFinal(enrollmentId: number, request: MakeupFinalRequest): Observable<GradeEntry> {
    return this.http.post<GradeEntry>(`${API}/enrollments/${enrollmentId}/makeup-final`, request);
  }

  expireIncompletes(): Observable<{ expired: number }> {
    return this.http.post<{ expired: number }>(`${API}/incompletes/expire`, {});
  }

  issueNonRegistrationWarnings(semesterId: number): Observable<NonRegistrationWarning[]> {
    return this.http.post<NonRegistrationWarning[]>(`${API}/semesters/${semesterId}/non-registration-warnings`, {});
  }

  nonRegistrationWarnings(studentId: number): Observable<NonRegistrationWarning[]> {
    return this.http.get<NonRegistrationWarning[]>(`${API}/students/${studentId}/non-registration-warnings`);
  }

  excuseNonRegistration(studentId: number, warningId: number, reason: string): Observable<void> {
    return this.http.post<void>(`${API}/students/${studentId}/non-registration-warnings/${warningId}/excuse`, { reason });
  }

  underMinimumLoad(semesterId: number): Observable<UnderMinimumLoad[]> {
    return this.http.get<UnderMinimumLoad[]>(`${API}/semesters/${semesterId}/under-minimum-load`);
  }

  minimumLoadExceptions(studentId: number): Observable<MinimumLoadException[]> {
    return this.http.get<MinimumLoadException[]>(`${API}/students/${studentId}/minimum-load-exceptions`);
  }

  grantMinimumLoadException(studentId: number, request: SemesterDecisionRequest): Observable<MinimumLoadException> {
    return this.http.post<MinimumLoadException>(`${API}/students/${studentId}/minimum-load-exceptions`, request);
  }

  revokeMinimumLoadException(studentId: number, exceptionId: number): Observable<void> {
    return this.http.delete<void>(`${API}/students/${studentId}/minimum-load-exceptions/${exceptionId}`);
  }

  transferCredits(studentId: number): Observable<TransferCredit[]> {
    return this.http.get<TransferCredit[]>(`${API}/students/${studentId}/transfer-credits`);
  }

  addTransferCredit(studentId: number, request: TransferCreditRequest): Observable<TransferCredit> {
    return this.http.post<TransferCredit>(`${API}/students/${studentId}/transfer-credits`, request);
  }

  removeTransferCredit(studentId: number, transferId: number): Observable<void> {
    return this.http.delete<void>(`${API}/students/${studentId}/transfer-credits/${transferId}`);
  }

  cancelSection(sectionId: number, reason: string): Observable<Section> {
    return this.http.post<Section>(`${API}/sections/${sectionId}/cancel`, { reason });
  }

  ranking(programId: number): Observable<RankingEntry[]> {
    return this.http.get<RankingEntry[]>(`${API}/programs/${programId}/ranking`);
  }

  // Users and audit
  users(filter: { search?: string; page: number; pageSize: number }): Observable<PagedResult<UserInfo>> {
    return this.http.get<PagedResult<UserInfo>>(`${API}/users`, { params: query(filter) });
  }

  createUser(request: RegisterRequest): Observable<UserInfo> {
    return this.http.post<UserInfo>(`${API}/users`, request);
  }

  assignRole(request: AssignUserRequest): Observable<UserInfo> {
    return this.http.post<UserInfo>(`${API}/users/roles`, request);
  }

  audit(filter: { entity?: string; key?: string; page: number; pageSize: number }): Observable<PagedResult<AuditEntry>> {
    return this.http.get<PagedResult<AuditEntry>>(`${API}/audit`, { params: query(filter) });
  }
}
