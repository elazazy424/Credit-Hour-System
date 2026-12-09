// Shapes of the Credit Hours System API (/api/v1). Enums travel as their names.

export type Term = 'Fall' | 'Spring' | 'Summer';
export type StudentStatus = 'Active' | 'Suspended' | 'Dismissed' | 'Graduated' | 'Withdrawn';
export type AcademicStanding = 'Good' | 'DeansList' | 'Probation' | 'FinalWarning' | 'Dismissed';
export type RequisiteType = 'Prerequisite' | 'Corequisite';
export type GradeStatus = 'NotEntered' | 'Draft' | 'Submitted' | 'Approved' | 'Published';
export type EnrollmentStatus = 'PendingApproval' | 'Registered' | 'Dropped' | 'Withdrawn' | 'Rejected' | 'Completed';
export type MeetingType = 'Lecture' | 'Lab' | 'Tutorial';
/** Secondary-school track (bylaw art. 2): science-track students pass "Math 2" before level 2 courses. */
export type SecondaryTrack = 'Mathematics' | 'Science';
/** Hybrid sections are taught 60–70% face to face (bylaw art. 7). */
export type DeliveryMode = 'FaceToFace' | 'Hybrid';
/** Overall rating from the cumulative GPA (bylaw art. 28). */
export type Rating = 'Excellent' | 'VeryGood' | 'Good' | 'Pass' | 'Weak' | 'VeryWeak';
export type DayOfWeek = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday';

export const STUDENT_STATUSES: StudentStatus[] = ['Active', 'Suspended', 'Dismissed', 'Graduated', 'Withdrawn'];
/** Standings the system gives now. DeansList stays in the type for older records only. */
export const STANDINGS: AcademicStanding[] = ['Good', 'Probation', 'FinalWarning', 'Dismissed'];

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
  scienceTrackMathCourseId: number | null;
  scienceTrackMathCourseCode: string | null;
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
  /** Practical course: coursework 10 plus a 10-mark practical exam (bylaw art. 27). */
  hasPracticalExam: boolean;
  departmentId: number;
  departmentName: string;
  requisites: Requisite[];
  /** Graded P / NP, outside the GPA and the hours passed (e.g. summer training, art. 21). */
  isPassFail: boolean;
  /** Hours passed needed before registering (e.g. 66 for summer training). */
  minimumEarnedHours: number | null;
  /** Humanities or social sciences: 2 credit hours instead of 3 (bylaw arts. 24 and 25). */
  isHumanities: boolean;
  /** The course this one continues in the next regular semester (Senior Project 2 after 1, art. 22). */
  continuesCourseId: number | null;
  continuesCourseCode: string | null;
  /** Weekly teaching hours (bylaw part 2): lectures, exercises (tutorials) and practical (lab). */
  lectureHours: number;
  exerciseHours: number;
  practicalHours: number;
}

export interface CourseRequest {
  code: string;
  title: string;
  description: string | null;
  creditHours: number;
  departmentId: number;
  isActive: boolean;
  hasPracticalExam: boolean;
  isPassFail: boolean;
  minimumEarnedHours: number | null;
  isHumanities: boolean;
  continuesCourseId: number | null;
  lectureHours: number;
  exerciseHours: number;
  practicalHours: number;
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
  /** 1–4, from the hours passed (32 / 66 / 102). */
  level: number;
  /** Academic warnings received so far (dismissal at 6). */
  warningCount: number;
  secondaryTrack: SecondaryTrack;
  /** Takes courses without working toward the degree. */
  isAuditor: boolean;
  /** Program changes so far (at most 2). */
  programChanges: number;
  rating: Rating;
  /** Failed or was barred from a course at the college they transferred from: no honours (art. 12). */
  failedAtPreviousInstitution: boolean;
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
  secondaryTrack: SecondaryTrack;
  isAuditor: boolean;
  failedAtPreviousInstitution: boolean;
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
  /** Fewest students to open the section (0 = no minimum). */
  minimumEnrollment: number;
  isCancelled: boolean;
  belowMinimum: boolean;
  deliveryMode: DeliveryMode;
  faceToFacePercent: number | null;
  finalExamAt: string | null;
  finalExamOnline: boolean;
}

/** Section settings sent when creating or editing a section (bylaw arts. 7, 8, 26). */
export interface SectionSettings {
  minimumEnrollment: number;
  deliveryMode: DeliveryMode;
  faceToFacePercent: number | null;
  finalExamAt: string | null;
  finalExamOnline: boolean;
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
  scienceTrackMathCourseId: number | null;
}

export interface StudyPlanCourse {
  courseId: number;
  courseCode: string;
  courseTitle: string;
  creditHours: number;
  category: CourseCategory;
  recommendedLevel: number;
  /** 1 (Fall) or 2 (Spring) of the level in the suggested plan; null for electives taken any time. */
  recommendedSemester: number | null;
  requirementGroupId: number | null;
  requirementGroupName: string | null;
}

export interface StudyPlanCourseRequest {
  courseId: number;
  category: CourseCategory;
  recommendedLevel: number;
  recommendedSemester: number | null;
  requirementGroupId: number | null;
}

/** A part of a program's hours, e.g. humanities 12; plannedHours adds up the plan's courses in it. */
export interface RequirementGroup {
  id: number;
  programId: number;
  name: string;
  requiredHours: number;
  sortOrder: number;
  plannedHours: number;
}

export interface RequirementGroupRequest {
  name: string;
  requiredHours: number;
  sortOrder: number;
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

export interface SectionRequest extends SectionSettings {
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
  practicalExam: number | null;
  final: number | null;
  total: number | null;
  letter: string | null;
  gradePoints: number | null;
  absences: number;
  examBarred: boolean;
  /** The board accepted the barred student's excuse: the grade is I. */
  absenceExcused: boolean;
  /** The best letter this retake can earn, if capped. */
  gradeCap: string | null;
  /** A final missed with an accepted excuse: I until the make-up final (art. 17). */
  missedFinalExcused: boolean;
  /** The make-up final must be sat by this day, or the I becomes W. */
  incompleteDeadline: string | null;
}

/** Most marks for each part; practicalExam is null for courses without one. */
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
  isPassFail: boolean;
  limits: GradeLimits;
  entries: GradeEntry[];
}

export interface GradeCorrectionRequest {
  midterm: number;
  coursework: number;
  practicalExam: number | null;
  final: number;
  reason: string;
}

// Board decisions recorded by the registrar (bylaw arts. 10, 14, 16, 18, 20)

export interface PrerequisiteWaiver {
  id: number;
  studentId: number;
  courseId: number;
  courseCode: string;
  requiredCourseId: number;
  requiredCourseCode: string;
  reason: string;
  grantedAt: string;
  grantedBy: string | null;
}

export interface Suspension {
  id: number;
  studentId: number;
  semesterId: number;
  semesterName: string;
  reason: string;
  approvedAt: string;
  approvedBy: string | null;
}

export interface LateWithdrawalRequest {
  excuseAccepted: boolean;
  reason: string;
}

export interface SemesterWithdrawalRequest {
  semesterId: number;
  excuseAccepted: boolean;
  reason: string;
}

export interface PrerequisiteWaiverRequest {
  courseId: number;
  requiredCourseId: number;
  reason: string;
}

/** Used for suspensions and the final chance (the first semester of the chance). */
export interface SemesterDecisionRequest {
  semesterId: number;
  reason: string;
}

export interface MissedFinalRequest {
  examDate: string;
  excuseSubmittedOn: string;
  reason: string;
}

export interface MakeupFinalRequest {
  final: number;
  reason: string;
}

export interface NonRegistrationWarning {
  id: number;
  studentId: number;
  studentNumber: string;
  studentName: string;
  semesterId: number;
  semesterName: string;
  issuedAt: string;
  issuedBy: string | null;
}

export interface MinimumLoadException {
  id: number;
  studentId: number;
  semesterId: number;
  semesterName: string;
  reason: string;
  approvedAt: string;
  approvedBy: string | null;
}

export interface UnderMinimumLoad {
  studentId: number;
  studentNumber: string;
  studentName: string;
  registeredHours: number;
  minimumHours: number;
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
  /** Passed under the semester system: converted with table 2 of art. 2 (50% passes). */
  fromSemesterSystem: boolean;
}

export interface TransferCreditRequest {
  courseId: number;
  institution: string;
  originalCourse: string;
  mark: number;
  reason: string;
  fromSemesterSystem: boolean;
}

export interface RankingEntry {
  rank: number;
  studentId: number;
  studentNumber: string;
  studentName: string;
  admissionYear: number;
  cumulativeGpa: number;
  earnedCreditHours: number;
  rating: Rating;
  honours: boolean;
  graduated: boolean;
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
