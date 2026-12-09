// Shapes of the Credit Hours System API (/api/v1) used by the student portal. Enums travel as their names.

export type Term = 'Fall' | 'Spring' | 'Summer';
export type StudentStatus = 'Active' | 'Suspended' | 'Dismissed' | 'Graduated' | 'Withdrawn';
export type AcademicStanding = 'Good' | 'DeansList' | 'Probation' | 'FinalWarning' | 'Dismissed';
export type GradeStatus = 'NotEntered' | 'Draft' | 'Submitted' | 'Approved' | 'Published';
export type EnrollmentStatus = 'PendingApproval' | 'Registered' | 'Dropped' | 'Withdrawn' | 'Rejected' | 'Completed';
export type MeetingType = 'Lecture' | 'Lab' | 'Tutorial';
export type DayOfWeek = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday';
export type CourseCategory = 'Mandatory' | 'Elective';
export type HoldType = 'Financial' | 'Disciplinary' | 'Administrative' | 'Library';
export type WaitlistStatus = 'Waiting' | 'Enrolled' | 'Cancelled' | 'Skipped';
/** Status of a study-plan course in the degree audit. */
export type AuditStatus = 'Passed' | 'Transferred' | 'PendingPrerequisite' | 'InProgress' | 'Failed' | 'NotTaken';
/** Overall rating from the cumulative GPA (bylaw art. 28). */
export type Rating = 'Excellent' | 'VeryGood' | 'Good' | 'Pass' | 'Weak' | 'VeryWeak';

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
  rating: Rating;
  isAuditor: boolean;
}

export interface StudentDetails {
  summary: Student;
  nationalId: string | null;
  dateOfBirth: string | null;
  hasActiveHolds: boolean;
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

export interface RegistrationSummary {
  studentId: number;
  semesterId: number;
  semesterName: string;
  maximumHours: number;
  registeredHours: number;
  registrationOpen: boolean;
  activeHolds: string[];
  enrollments: Enrollment[];
  /** Fewest hours this semester (bylaw art. 13): 9 in a regular semester, 0 in summer or with the board's exception. */
  minimumHours: number;
  belowMinimum: boolean;
  /** Didn't register in the first two weeks: academic warning, no study this semester (art. 11). */
  notRegisteredWarning: boolean;
}

/** A section the student can see when registering, and whether they can enroll in it (with the API's reasons if not). */
export interface AvailableSection {
  section: Section;
  canEnroll: boolean;
  reasons: string[];
}

export interface EnrollOutcome {
  enrollment: Enrollment;
  message: string;
}

export interface WaitlistEntry {
  id: number;
  studentId: number;
  studentName: string;
  sectionId: number;
  courseCode: string;
  sectionCode: string;
  position: number;
  status: WaitlistStatus;
  joinedAt: string;
  note: string | null;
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

export interface Hold {
  id: number;
  studentId: number;
  type: HoldType;
  reason: string;
  blocksRegistration: boolean;
  placedAt: string;
  placedBy: string | null;
  releasedAt: string | null;
  releasedBy: string | null;
}

export interface TranscriptCourse {
  courseCode: string;
  courseTitle: string;
  creditHours: number;
  letter: string | null;
  gradePoints: number | null;
  isRetake: boolean;
  countsInGpa: boolean;
}

export interface TranscriptSemester {
  semesterId: number;
  semesterName: string;
  courses: TranscriptCourse[];
  semesterGpa: number;
  cumulativeGpa: number;
  earnedHours: number;
  standing: AcademicStanding;
  rating: Rating;
  /** The student didn't register for this semester (academic warning, art. 11). */
  notRegistered: boolean;
}

/** A course passed elsewhere and counted after academic clearing (bylaw art. 3). */
/** A course of the catalog: what it covers and its weekly teaching hours (bylaw part 2). */
export interface CourseInfo {
  id: number;
  code: string;
  title: string;
  description: string | null;
  creditHours: number;
  lectureHours: number;
  exerciseHours: number;
  practicalHours: number;
}

export interface TransferCredit {
  id: number;
  courseId: number;
  courseCode: string;
  courseTitle: string;
  creditHours: number;
  institution: string;
  originalCourse: string;
  mark: number;
  letter: string;
  reason: string;
  approvedAt: string;
  approvedBy: string | null;
  /** Passed under the semester system: converted with table 2 of bylaw art. 2 (50% passes). */
  fromSemesterSystem: boolean;
}

export interface Transcript {
  studentId: number;
  studentNumber: string;
  studentName: string;
  programName: string;
  semesters: TranscriptSemester[];
  cumulativeGpa: number;
  earnedCreditHours: number;
  standing: AcademicStanding;
  rating: Rating;
  transferCredits: TransferCredit[];
}

export interface AuditCourse {
  courseCode: string;
  courseTitle: string;
  creditHours: number;
  category: CourseCategory;
  recommendedLevel: number;
  status: AuditStatus;
  letter: string | null;
  /** 1 or 2 of the recommended level in the suggested plan; null for courses taken any time. */
  recommendedSemester: number | null;
  /** The part of the program's hours it counts toward, e.g. "Humanities and social sciences". */
  requirementGroup: string | null;
}

/** One part of the program's hours (bylaw part 2) and the hours of it passed so far. */
export interface RequirementGroupAudit {
  name: string;
  requiredHours: number;
  earnedHours: number;
  completed: boolean;
}

export interface DegreeAudit {
  studentId: number;
  programName: string;
  requiredCreditHours: number;
  earnedCreditHours: number;
  requiredElectiveHours: number;
  earnedElectiveHours: number;
  cumulativeGpa: number;
  minimumGraduationGpa: number;
  mandatoryCourses: AuditCourse[];
  electiveCourses: AuditCourse[];
  eligibleToGraduate: boolean;
  outstandingRequirements: string[];
  /** Bylaw art. 20: at least 7 regular semesters to graduate, dismissal after 20. */
  regularSemestersStudied: number;
  minimumRegularSemesters: number;
  regularSemestersElapsed: number;
  maximumRegularSemesters: number;
  rating: Rating;
  /** Bylaw art. 12: Very good in every level, within 4 years, never failed or barred. */
  honoursEligible: boolean;
  honoursNotes: string[];
  requirementGroups: RequirementGroupAudit[] | null;
}

export interface AppNotification {
  id: number;
  title: string;
  body: string;
  createdAt: string;
  readAt: string | null;
}
