// Shapes of the Credit Hours System API (/api/v1) used by the teaching staff portal. Enums travel as their names.

export type Term = 'Fall' | 'Spring' | 'Summer';
export type StudentStatus = 'Active' | 'Suspended' | 'Dismissed' | 'Graduated' | 'Withdrawn';
export type AcademicStanding = 'Good' | 'DeansList' | 'Probation' | 'FinalWarning' | 'Dismissed';
export type GradeStatus = 'NotEntered' | 'Draft' | 'Submitted' | 'Approved' | 'Published';
export type EnrollmentStatus = 'PendingApproval' | 'Registered' | 'Dropped' | 'Withdrawn' | 'Rejected' | 'Completed';
export type MeetingType = 'Lecture' | 'Lab' | 'Tutorial';
export type DayOfWeek = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday';
export type InstructorRank = 'Professor' | 'AssociateProfessor' | 'AssistantProfessor' | 'Lecturer' | 'TeachingAssistant';

/** Teaching days, in timetable order. */
export const WEEK_DAYS: DayOfWeek[] = ['Saturday', 'Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'];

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

export interface TimetableEntry {
  sectionId: number;
  courseCode: string;
  courseTitle: string;
  sectionCode: string;
  type: MeetingType;
  day: DayOfWeek;
  startTime: string;
  endTime: string;
  roomName: string;
  instructorName: string;
}

export interface Instructor {
  id: number;
  fullName: string;
  email: string;
  rank: InstructorRank;
  departmentId: number;
  departmentName: string;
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

export interface Course {
  id: number;
  code: string;
  title: string;
  creditHours: number;
  isActive: boolean;
  departmentId: number;
  departmentName: string;
}

/** One student's marks. The sheet's limits say the most for each part. */
export interface GradeEntry {
  enrollmentId: number;
  studentId: number;
  studentNumber: string;
  studentName: string;
  midterm: number | null;
  coursework: number | null;
  practicalExam: number | null;
  final: number | null;
  total: number | null;
  letter: string | null;
  gradePoints: number | null;
  absences: number;
  examBarred: boolean;
  /** The board accepted the barred student's excuse: the grade is I (incomplete). */
  absenceExcused: boolean;
  /** The best letter a retake can earn (B+, C+, D+ or B), if any. */
  gradeCap: string | null;
  /** Missed the final with an accepted excuse: I until the make-up final, recorded by the registrar (art. 17). */
  missedFinalExcused: boolean;
  incompleteDeadline: string | null;
}

/** Most marks for each part (bylaw art. 27). practicalExam is null for courses without a practical exam. */
export interface GradeLimits {
  midterm: number;
  coursework: number;
  practicalExam: number | null;
  final: number;
}

export interface GradeSheet {
  sectionId: number;
  courseCode: string;
  courseTitle: string;
  sectionCode: string;
  semesterName: string;
  status: GradeStatus;
  hasPracticalExam: boolean;
  /** Graded P / NP instead of a letter (e.g. summer training). */
  isPassFail: boolean;
  limits: GradeLimits;
  entries: GradeEntry[];
}

export interface GradeInput {
  enrollmentId: number;
  midterm: number | null;
  coursework: number | null;
  practicalExam: number | null;
  final: number | null;
}

export interface AttendanceEntry {
  enrollmentId: number;
  studentId: number;
  studentName: string;
  absentWeeks: number[];
  absencePercent: number;
  examBarred: boolean;
}

export interface AppNotification {
  id: number;
  title: string;
  body: string;
  createdAt: string;
  readAt: string | null;
}
