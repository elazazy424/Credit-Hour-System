// Shapes of the Credit Hours System API (/api/v1). Enums travel as their names.

export type Term = 'Fall' | 'Spring' | 'Summer';
export type StudentStatus = 'Active' | 'Suspended' | 'Dismissed' | 'Graduated' | 'Withdrawn';
export type AcademicStanding = 'Good' | 'DeansList' | 'Probation' | 'FinalWarning' | 'Dismissed';
export type RequisiteType = 'Prerequisite' | 'Corequisite';
export type GradeStatus = 'NotEntered' | 'Draft' | 'Submitted' | 'Approved' | 'Published';
export type EnrollmentStatus = 'PendingApproval' | 'Registered' | 'Dropped' | 'Withdrawn' | 'Rejected' | 'Completed';
export type MeetingType = 'Lecture' | 'Lab' | 'Tutorial';
export type DayOfWeek = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday';

export const STUDENT_STATUSES: StudentStatus[] = ['Active', 'Suspended', 'Dismissed', 'Graduated', 'Withdrawn'];
export const STANDINGS: AcademicStanding[] = ['Good', 'DeansList', 'Probation', 'FinalWarning', 'Dismissed'];

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasNextPage: boolean;
}

/** RFC 7807 problem details returned by the API for every error. */
export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
  errors?: Record<string, string[]>;
}

export interface UserInfo {
  id: string;
  userName: string;
  displayName: string | null;
  email: string | null;
  roles: string[];
  studentId: number | null;
  instructorId: number | null;
}

export interface TokenResponse {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  refreshTokenExpiresAt: string;
  user: UserInfo;
}

export interface Department {
  id: number;
  code: string;
  name: string;
  facultyId: number;
  facultyName: string;
  headInstructorId: number | null;
  headInstructorName: string | null;
}

export interface Program {
  id: number;
  code: string;
  name: string;
  departmentId: number;
  departmentName: string;
  requiredCreditHours: number;
  requiredElectiveHours: number;
  minimumGraduationGpa: number;
}

export interface Requisite {
  courseId: number;
  courseCode: string;
  courseTitle: string;
  type: RequisiteType;
}

export interface Course {
  id: number;
  code: string;
  title: string;
  description: string | null;
  creditHours: number;
  isActive: boolean;
  departmentId: number;
  departmentName: string;
  requisites: Requisite[];
}

export interface CourseRequest {
  code: string;
  title: string;
  description: string | null;
  creditHours: number;
  departmentId: number;
  isActive: boolean;
}

export interface Instructor {
  id: number;
  fullName: string;
  email: string;
  rank: InstructorRank;
  departmentId: number;
  departmentName: string;
}

export interface Student {
  id: number;
  studentNumber: string;
  fullName: string;
  email: string;
  phone: string | null;
  programId: number;
  programName: string;
  advisorId: number | null;
  advisorName: string | null;
  admissionYear: number;
  status: StudentStatus;
  cumulativeGpa: number;
  earnedCreditHours: number;
  standing: AcademicStanding;
}

export interface StudentDetails {
  summary: Student;
  nationalId: string | null;
  dateOfBirth: string | null;
  hasActiveHolds: boolean;
}

export interface StudentRequest {
  studentNumber: string;
  fullName: string;
  email: string;
  nationalId: string | null;
  dateOfBirth: string | null;
  phone: string | null;
  programId: number;
  advisorId: number | null;
  admissionYear: number;
  status: StudentStatus;
}

export interface Semester {
  id: number;
  name: string;
  term: Term;
  year: number;
  startDate: string;
  endDate: string;
  registrationStart: string;
  registrationEnd: string;
  addDropDeadline: string;
  withdrawDeadline: string;
}

export interface Meeting {
  id: number;
  type: MeetingType;
  day: DayOfWeek;
  startTime: string;
  endTime: string;
  roomId: number;
  roomName: string;
  instructorId: number;
  instructorName: string;
}

export interface Section {
  id: number;
  courseId: number;
  courseCode: string;
  courseTitle: string;
  creditHours: number;
  semesterId: number;
  semesterName: string;
  code: string;
  capacity: number;
  enrolledCount: number;
  waitlistCount: number;
  gradeStatus: GradeStatus;
  meetings: Meeting[];
}

export interface Enrollment {
  id: number;
  studentId: number;
  studentNumber: string;
  studentName: string;
  sectionId: number;
  courseCode: string;
  courseTitle: string;
  creditHours: number;
  sectionCode: string;
  semesterId: number;
  semesterName: string;
  status: EnrollmentStatus;
  isRetake: boolean;
  requestedAt: string;
  advisorComment: string | null;
  letterGrade: string | null;
}

export type InstructorRank = 'Professor' | 'AssociateProfessor' | 'AssistantProfessor' | 'Lecturer' | 'TeachingAssistant';
export type CourseCategory = 'Mandatory' | 'Elective';
export const INSTRUCTOR_RANKS: InstructorRank[] = ['Professor', 'AssociateProfessor', 'AssistantProfessor', 'Lecturer', 'TeachingAssistant'];
export const TERMS: Term[] = ['Fall', 'Spring', 'Summer'];
export const MEETING_TYPES: MeetingType[] = ['Lecture', 'Lab', 'Tutorial'];
export const GRADE_STATUSES: GradeStatus[] = ['NotEntered', 'Draft', 'Submitted', 'Approved', 'Published'];
/** Teaching days, in timetable order. */
export const WEEK_DAYS: DayOfWeek[] = ['Saturday', 'Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'];
export const ROLES = ['Admin', 'Registrar', 'Instructor', 'Student'] as const;
export type Role = (typeof ROLES)[number];

export interface Faculty {
  id: number;
  code: string;
  name: string;
}

export interface FacultyRequest {
  code: string;
  name: string;
}

export interface DepartmentRequest {
  code: string;
  name: string;
  facultyId: number;
  headInstructorId: number | null;
}

export interface ProgramRequest {
  code: string;
  name: string;
  departmentId: number;
  requiredCreditHours: number;
  requiredElectiveHours: number;
  minimumGraduationGpa: number;
}

export interface StudyPlanCourse {
  courseId: number;
  courseCode: string;
  courseTitle: string;
  creditHours: number;
  category: CourseCategory;
  recommendedLevel: number;
}

export interface StudyPlanCourseRequest {
  courseId: number;
  category: CourseCategory;
  recommendedLevel: number;
}

export interface InstructorRequest {
  fullName: string;
  email: string;
  rank: InstructorRank;
  departmentId: number;
}

export interface SemesterRequest {
  name: string;
  term: Term;
  year: number;
  startDate: string;
  endDate: string;
  registrationStart: string;
  registrationEnd: string;
  addDropDeadline: string;
  withdrawDeadline: string;
}

export interface Room {
  id: number;
  name: string;
  building: string | null;
  capacity: number;
  type: MeetingType;
}

export interface RoomRequest {
  name: string;
  building: string | null;
  capacity: number;
  type: MeetingType;
}

export interface SectionRequest {
  courseId: number;
  semesterId: number;
  code: string;
  capacity: number;
}

export interface MeetingRequest {
  type: MeetingType;
  day: DayOfWeek;
  startTime: string;
  endTime: string;
  roomId: number;
  instructorId: number;
}

export interface GradeEntry {
  enrollmentId: number;
  studentId: number;
  studentNumber: string;
  studentName: string;
  midterm: number | null;
  coursework: number | null;
  preFinal: number | null;
  final: number | null;
  total: number | null;
  letter: string | null;
  gradePoints: number | null;
  absences: number;
  examBarred: boolean;
}

export interface GradeSheet {
  sectionId: number;
  courseCode: string;
  courseTitle: string;
  sectionCode: string;
  semesterName: string;
  status: GradeStatus;
  entries: GradeEntry[];
}

export interface GradeCorrectionRequest {
  midterm: number;
  coursework: number;
  preFinal: number;
  final: number;
  reason: string;
}

export interface AuditEntry {
  id: number;
  entityName: string;
  entityKey: string;
  action: string;
  changes: string;
  userName: string | null;
  reason: string | null;
  timestamp: string;
}

export interface RegisterRequest {
  userName: string;
  email: string;
  password: string;
  displayName: string;
}

export interface AssignUserRequest {
  userName: string;
  role: Role;
  studentId: number | null;
  instructorId: number | null;
}
