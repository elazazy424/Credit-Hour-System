/* =====================================================================================
   Credit Hours System - sample data for every table (SQL Server)
   -------------------------------------------------------------------------------------
   Use only on a development or test database, never in production.

   How to load it:
     1. Create an empty database with the schema (no demo data):
          dotnet ef database drop   --project CHS.DAL --startup-project "Credit Hours System.Api"
          dotnet ef database update --project CHS.DAL --startup-project "Credit Hours System.Api"
        Do NOT start the API in between: in Development it adds its own demo data to an empty database.
        If the database already has data, run samples/clear-data.sql first instead (stop the API).
     2. Run this script against that database (SSMS, Azure Data Studio or sqlcmd).
     3. Start the API. It sees the data, so it adds no demo data of its own.
   Then try the requests in samples/api-requests.http.

   Every login below uses the password  Test@12345
     admin, registrar                     staff
     dr.ahmed  (head of CSE)              dr.mona   (CSE, advisor)     eng.omar (CSE, advisor)
     dr.laila  (head of Mathematics)      dr.karim  (Mathematics)
     20230001 .. 20250001, 20220001       students (user name = student number)

   The story the data tells (today = 2 Dec 2026):
     Semester 1 Fall 2025, 2 Spring 2026   finished, grades published
     Semester 3 Fall 2026                  in progress, sections at each grade stage:
                                             section 8  CSE201  Draft        (dr.mona enters grades)
                                             section 9  CSE221  NotEntered   (attendance being taken)
                                             section 10 MTH201  Submitted    (waits for dr.laila, head of Mathematics)
                                             section 11 CSE101  Approved     (waits for the registrar to publish)
     Semester 4 Spring 2027                registration OPEN until 10 Feb 2027
                                             section 13 HUM101  full (2/2) with a waitlist
                                             enrollment 30      waits for advisor approval
     Student 1 Youssef  - good student
     Student 2 Nour     - failed MTH101 and retook it (capped at B+); GPA 1.40 gave her a first academic warning;
                          retakes CSE101 (a D) to raise her GPA, capped at B
     Student 3 Ahmed    - withdrew from HUM101 (W); has a registration waiting for approval
     Student 4 Salma    - Mathematics program
     Student 5 Hana     - new student
     Student 6 Mariam   - financial hold, on the waitlist of section 13
   ===================================================================================== */

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF EXISTS (SELECT 1 FROM dbo.Faculties)
    THROW 50000, 'The database already has data (probably the API''s demo data). Stop the API, run samples/clear-data.sql, then run this script again.', 1;

BEGIN TRANSACTION;

/* ---------------------------------------------------------------- Faculties */
SET IDENTITY_INSERT dbo.Faculties ON;
INSERT dbo.Faculties (Id, Code, Name) VALUES
 (1, N'ENG', N'Faculty of Engineering'),
 (2, N'SCI', N'Faculty of Science');
SET IDENTITY_INSERT dbo.Faculties OFF;

/* ---------------------------------------------------------------- Departments (heads set after instructors exist) */
SET IDENTITY_INSERT dbo.Departments ON;
INSERT dbo.Departments (Id, Code, Name, FacultyId, HeadInstructorId) VALUES
 (1, N'CSE', N'Computer Science and Engineering', 1, NULL),
 (2, N'MTH', N'Mathematics',                      2, NULL);
SET IDENTITY_INSERT dbo.Departments OFF;

/* ---------------------------------------------------------------- Instructors */
SET IDENTITY_INSERT dbo.Instructors ON;
INSERT dbo.Instructors (Id, FullName, Email, Rank, DepartmentId) VALUES
 (1, N'Dr. Ahmed Hassan',  N'ahmed.hassan@uni.example.edu',  N'Professor',          1),
 (2, N'Dr. Mona Saleh',    N'mona.saleh@uni.example.edu',    N'AssistantProfessor', 1),
 (3, N'Eng. Omar Fathy',   N'omar.fathy@uni.example.edu',    N'Lecturer',           1),
 (4, N'Dr. Laila Mahmoud', N'laila.mahmoud@uni.example.edu', N'Professor',          2),
 (5, N'Dr. Karim Nabil',   N'karim.nabil@uni.example.edu',   N'AssociateProfessor', 2);
SET IDENTITY_INSERT dbo.Instructors OFF;

UPDATE dbo.Departments SET HeadInstructorId = 1 WHERE Id = 1;
UPDATE dbo.Departments SET HeadInstructorId = 4 WHERE Id = 2;

/* ---------------------------------------------------------------- Programs */
SET IDENTITY_INSERT dbo.Programs ON;
INSERT dbo.Programs (Id, Code, Name, DepartmentId, RequiredCreditHours, RequiredElectiveHours, MinimumGraduationGpa) VALUES
 (1, N'CS',   N'BSc Computer Science', 1, 136, 12, 2.00),
 (2, N'MATH', N'BSc Mathematics',      2, 132,  9, 2.00);
SET IDENTITY_INSERT dbo.Programs OFF;

/* ---------------------------------------------------------------- Courses */
SET IDENTITY_INSERT dbo.Courses ON;
INSERT dbo.Courses (Id, Code, Title, Description, CreditHours, IsActive, HasPracticalExam, DepartmentId) VALUES
 ( 1, N'MTH101',  N'Calculus I',                      N'Limits, derivatives and integrals.',            3, 1, 0, 2),
 ( 2, N'MTH102',  N'Calculus II',                     N'Integration techniques, series.',               3, 1, 0, 2),
 ( 3, N'CSE101',  N'Introduction to Programming',     N'Programming fundamentals in C#.',               3, 1, 0, 1),
 ( 4, N'CSE102',  N'Object-Oriented Programming',     N'Classes, inheritance, interfaces.',             3, 1, 0, 1),
 ( 5, N'CSE102L', N'Object-Oriented Programming Lab', N'Weekly lab for CSE102.',                        1, 1, 1, 1),
 ( 6, N'CSE201',  N'Data Structures',                 N'Lists, trees, graphs, hashing.',                3, 1, 0, 1),
 ( 7, N'CSE221',  N'Database Systems',                N'Relational model, SQL, transactions.',          3, 1, 1, 1),
 ( 8, N'CSE351',  N'Artificial Intelligence',         N'Search, knowledge representation, learning.',   3, 1, 0, 1),
 ( 9, N'MTH201',  N'Linear Algebra',                  N'Vectors, matrices, eigenvalues.',               3, 1, 0, 2),
 (10, N'CSE361',  N'Web Development',                 N'HTTP, REST APIs, front-end basics.',            3, 1, 1, 1),
 (11, N'HUM101',  N'Technical Writing',               N'Reports, documentation, presentations.',        2, 1, 0, 1),
 (12, N'CSE390',  N'Legacy Systems',                  N'No longer offered.',                            3, 0, 0, 1);
-- Bylaw arts. 21 and 22: summer training (pass/fail, 4 hours, after 66 hours) and the graduation project (after 70% of the hours).
INSERT dbo.Courses (Id, Code, Title, Description, CreditHours, IsActive, HasPracticalExam, DepartmentId, IsPassFail, MinimumEarnedHours) VALUES
 (13, N'CSE399',  N'Summer Training',                 N'Field training, graded pass/fail.',             4, 1, 0, 1, 1, 66),
 (14, N'CSE499',  N'Graduation Project',              N'Final-year project.',                           3, 1, 0, 1, 0, 96);
SET IDENTITY_INSERT dbo.Courses OFF;

/* ---------------------------------------------------------------- CourseRequisites (CSE351 has two prerequisites) */
INSERT dbo.CourseRequisites (CourseId, RequiredCourseId, Type) VALUES
 ( 2, 1, N'Prerequisite'),   -- MTH102  needs MTH101
 ( 4, 3, N'Prerequisite'),   -- CSE102  needs CSE101
 ( 5, 4, N'Corequisite'),    -- CSE102L with CSE102 (passed or same semester)
 ( 6, 4, N'Prerequisite'),   -- CSE201  needs CSE102
 ( 7, 3, N'Prerequisite'),   -- CSE221  needs CSE101
 ( 8, 6, N'Prerequisite'),   -- CSE351  needs CSE201
 ( 8, 2, N'Prerequisite'),   -- CSE351  needs MTH102
 ( 9, 1, N'Prerequisite'),   -- MTH201  needs MTH101
 (10, 7, N'Prerequisite');   -- CSE361  needs CSE221

/* ---------------------------------------------------------------- StudyPlanCourses */
INSERT dbo.StudyPlanCourses (ProgramId, CourseId, Category, RecommendedLevel) VALUES
 (1,  1, N'Mandatory', 1), (1,  3, N'Mandatory', 1), (1, 11, N'Mandatory', 1),
 (1,  2, N'Mandatory', 1), (1,  4, N'Mandatory', 1), (1,  5, N'Mandatory', 1),
 (1,  6, N'Mandatory', 2), (1,  7, N'Mandatory', 2), (1,  9, N'Mandatory', 2),
 (1,  8, N'Elective',  3), (1, 10, N'Elective',  3),
 (1, 13, N'Mandatory', 3), (1, 14, N'Mandatory', 4),
 (2,  1, N'Mandatory', 1), (2,  2, N'Mandatory', 1), (2,  9, N'Mandatory', 2),
 (2,  3, N'Elective',  1);

/* ---------------------------------------------------------------- Semesters */
SET IDENTITY_INSERT dbo.Semesters ON;
INSERT dbo.Semesters (Id, Name, Term, Year, StartDate, EndDate, RegistrationStart, RegistrationEnd, AddDropDeadline, WithdrawDeadline) VALUES
 (1, N'Fall 2025',   N'Fall',   2025, '2025-09-20', '2026-01-20', '2025-09-01', '2025-09-25', '2025-10-02', '2025-11-07'),
 (2, N'Spring 2026', N'Spring', 2026, '2026-02-08', '2026-06-10', '2026-01-25', '2026-02-12', '2026-02-19', '2026-03-28'),
 (3, N'Fall 2026',   N'Fall',   2026, '2026-09-19', '2027-01-20', '2026-09-01', '2026-09-24', '2026-10-01', '2026-11-06'),
 (4, N'Spring 2027', N'Spring', 2027, '2027-02-07', '2027-06-10', '2026-11-25', '2027-02-10', '2027-02-17', '2027-03-27');
SET IDENTITY_INSERT dbo.Semesters OFF;

/* ---------------------------------------------------------------- Rooms */
SET IDENTITY_INSERT dbo.Rooms ON;
INSERT dbo.Rooms (Id, Name, Building, Capacity, Type) VALUES
 (1, N'A101', N'Building A', 120, N'Lecture'),
 (2, N'A102', N'Building A',  60, N'Lecture'),
 (3, N'B201', N'Building B',  40, N'Lecture'),
 (4, N'LAB1', N'Building C',  30, N'Lab'),
 (5, N'LAB2', N'Building C',  25, N'Lab');
SET IDENTITY_INSERT dbo.Rooms OFF;

/* ---------------------------------------------------------------- Students (GPA, hours and standing match SemesterRecords below) */
SET IDENTITY_INSERT dbo.Students ON;
INSERT dbo.Students (Id, StudentNumber, FullName, Email, NationalId, DateOfBirth, Phone, ProgramId, AdvisorId, AdmissionYear, Status, CumulativeGpa, EarnedCreditHours, Standing, WarningCount) VALUES
 (1, N'20230001', N'Youssef Ali',    N'youssef.ali@student.example.edu',    N'30501011234567', '2005-01-01', N'+201000000001', 1, 2, 2023, N'Active', 3.79, 15, N'Good',      0),
 (2, N'20230002', N'Nour Ibrahim',   N'nour.ibrahim@student.example.edu',   N'30503151234568', '2005-03-15', N'+201000000002', 1, 2, 2023, N'Active', 1.40, 11, N'Probation', 1),
 (3, N'20240001', N'Ahmed Samir',    N'ahmed.samir@student.example.edu',    N'30607201234569', '2006-07-20', NULL,             1, 3, 2024, N'Active', 2.85,  6, N'Good',      0),
 (4, N'20240002', N'Salma Adel',     N'salma.adel@student.example.edu',     N'30611301234570', '2006-11-30', N'+201000000004', 2, 5, 2024, N'Active', 4.00,  6, N'Good',      0),
 (5, N'20250001', N'Hana Mostafa',   N'hana.mostafa@student.example.edu',   N'30702021234571', '2007-02-02', NULL,             1, 2, 2025, N'Active', 0.00,  0, N'Good',      0),
 (6, N'20220001', N'Mariam Tarek',   N'mariam.tarek@student.example.edu',   N'30409091234572', '2004-09-09', N'+201000000006', 1, 2, 2022, N'Active', 3.30,  3, N'Good',      0);
SET IDENTITY_INSERT dbo.Students OFF;

/* ---------------------------------------------------------------- Sections (EnrolledCount = PendingApproval + Registered + Completed) */
SET IDENTITY_INSERT dbo.Sections ON;
INSERT dbo.Sections (Id, CourseId, SemesterId, Code, Capacity, EnrolledCount, GradeStatus) VALUES
 -- Fall 2025
 ( 1,  1, 1, N'01', 60, 3, N'Published'),
 ( 2,  3, 1, N'01', 30, 4, N'Published'),
 ( 3, 11, 1, N'01', 40, 2, N'Published'),
 -- Spring 2026
 ( 4,  2, 2, N'01', 60, 2, N'Published'),
 ( 5,  4, 2, N'01', 60, 2, N'Published'),
 ( 6,  5, 2, N'01', 25, 1, N'Published'),
 ( 7,  1, 2, N'01', 40, 2, N'Published'),
 -- Fall 2026 (in progress)
 ( 8,  6, 3, N'01', 40, 2, N'Draft'),
 ( 9,  7, 3, N'01', 40, 3, N'NotEntered'),
 (10,  9, 3, N'01', 50, 3, N'Submitted'),
 (11,  3, 3, N'01', 60, 2, N'Approved'),
 -- Spring 2027 (registration open)
 (12,  8, 4, N'01', 30, 0, N'NotEntered'),
 (13, 11, 4, N'01',  2, 2, N'NotEntered'),
 (14,  2, 4, N'01', 60, 1, N'NotEntered'),
 (15,  4, 4, N'01', 40, 0, N'NotEntered'),
 (16,  5, 4, N'01', 25, 0, N'NotEntered'),
 (17,  6, 4, N'01', 40, 0, N'NotEntered'),
 (18,  1, 4, N'01', 60, 0, N'NotEntered');
SET IDENTITY_INSERT dbo.Sections OFF;

/* Bylaw arts. 2, 7, 8 and 26: CS science-track students pass MTH102 before level 2 courses; Spring 2027 sections
   need at least 10 students, CSE351 is hybrid (60% face to face) and its final is online. */
UPDATE dbo.Programs SET ScienceTrackMathCourseId = 2 WHERE Id = 1;
UPDATE dbo.Sections SET MinimumEnrollment = 10 WHERE SemesterId = 4;
UPDATE dbo.Sections SET DeliveryMode = N'Hybrid', FaceToFacePercent = 60,
    FinalExamAt = '2027-06-01T09:00:00+02:00', FinalExamOnline = 1 WHERE Id = 12;

/* ---------------------------------------------------------------- SectionMeetings (Day: 0 = Sunday ... 6 = Saturday). No room/instructor clashes. */
SET IDENTITY_INSERT dbo.SectionMeetings ON;
INSERT dbo.SectionMeetings (Id, SectionId, Type, Day, StartTime, EndTime, RoomId, InstructorId) VALUES
 ( 1,  1, N'Lecture', 0, '08:00', '10:00', 1, 4),
 ( 2,  2, N'Lecture', 0, '10:00', '12:00', 1, 1),
 ( 3,  2, N'Lab',     2, '10:00', '12:00', 4, 3),
 ( 4,  3, N'Lecture', 1, '08:00', '10:00', 3, 3),
 ( 5,  4, N'Lecture', 0, '08:00', '10:00', 1, 4),
 ( 6,  5, N'Lecture', 1, '10:00', '12:00', 2, 1),
 ( 7,  6, N'Lab',     2, '12:00', '14:00', 4, 3),
 ( 8,  7, N'Lecture', 3, '08:00', '10:00', 2, 5),
 ( 9,  8, N'Lecture', 0, '10:00', '12:00', 2, 2),
 (10,  8, N'Tutorial',2, '10:00', '12:00', 2, 2),
 (11,  9, N'Lecture', 1, '08:00', '10:00', 1, 1),
 (12, 10, N'Lecture', 3, '10:00', '12:00', 1, 5),
 (13, 11, N'Lecture', 4, '08:00', '10:00', 1, 3),
 (14, 12, N'Lecture', 0, '10:00', '12:00', 3, 1),
 (15, 13, N'Lecture', 1, '12:00', '14:00', 3, 3),
 (16, 14, N'Lecture', 2, '08:00', '10:00', 1, 4),
 (17, 15, N'Lecture', 3, '10:00', '12:00', 2, 2),
 (18, 16, N'Lab',     4, '12:00', '14:00', 4, 3),
 (19, 17, N'Lecture', 0, '08:00', '10:00', 2, 2),
 (20, 18, N'Lecture', 4, '08:00', '10:00', 1, 5);
SET IDENTITY_INSERT dbo.SectionMeetings OFF;

/* ---------------------------------------------------------------- Enrollments
   Marks (bylaw art. 27): Midterm /20, Coursework (continuous assessment) /20, Final /60.
   Courses with a practical exam (CSE102L, CSE221, CSE361): Midterm /20, PracticalExam /10, Coursework /10, Final /60.
   Letter uses the enum names (APlus, BPlus, ...). GradeCap is the retake cap (bylaw art. 19). */
SET IDENTITY_INSERT dbo.Enrollments ON;
INSERT dbo.Enrollments (Id, StudentId, SectionId, Status, IsRetake, RequestedAt, DecidedAt, AdvisorComment, Midterm, Coursework, PracticalExam, Final, Total, Letter, GradePoints, ExamBarred, AbsenceExcused, GradeCap) VALUES
 -- Fall 2025
 ( 1, 1,  1, N'Completed', 0, '2025-09-05T10:00:00+02:00', '2025-09-06T09:00:00+02:00', NULL, 18, 18, NULL, 56, 92, N'AMinus', 3.70, 0, 0, NULL),
 ( 2, 1,  2, N'Completed', 0, '2025-09-05T10:01:00+02:00', '2025-09-06T09:00:00+02:00', NULL, 20, 19, NULL, 58, 97, N'APlus',  4.00, 0, 0, NULL),
 ( 3, 1,  3, N'Completed', 0, '2025-09-05T10:02:00+02:00', '2025-09-06T09:00:00+02:00', NULL, 16, 17, NULL, 52, 85, N'BPlus',  3.30, 0, 0, NULL),
 ( 7, 2,  1, N'Completed', 0, '2025-09-06T11:00:00+02:00', '2025-09-07T09:00:00+02:00', NULL,  9,  8, NULL, 25, 42, N'F',      0.00, 0, 0, NULL),
 ( 8, 2,  2, N'Completed', 0, '2025-09-06T11:01:00+02:00', '2025-09-07T09:00:00+02:00', NULL, 11, 12, NULL, 37, 60, N'D',      1.00, 0, 0, NULL),
 ( 9, 2,  3, N'Completed', 0, '2025-09-06T11:02:00+02:00', '2025-09-07T09:00:00+02:00', NULL, 12, 14, NULL, 42, 68, N'CMinus', 1.70, 0, 0, NULL),
 (12, 3,  2, N'Completed', 0, '2025-09-08T12:00:00+02:00', '2025-09-08T15:00:00+02:00', NULL, 14, 15, NULL, 48, 77, N'BMinus', 2.70, 0, 0, NULL),
 (13, 3,  3, N'Withdrawn', 0, '2025-09-08T12:01:00+02:00', '2025-11-20T10:00:00+02:00', NULL, NULL, NULL, NULL, NULL, NULL, N'W', NULL, 0, 0, NULL),
 (15, 4,  1, N'Completed', 0, '2025-09-09T09:00:00+02:00', '2025-09-09T12:00:00+02:00', NULL, 20, 20, NULL, 59, 99, N'APlus',  4.00, 0, 0, NULL),
 (17, 6,  2, N'Completed', 0, '2025-09-10T09:00:00+02:00', '2025-09-10T12:00:00+02:00', NULL, 16, 17, NULL, 52, 85, N'BPlus',  3.30, 0, 0, NULL),
 -- Spring 2026 (enrollment 10 is Nour's retake of the MTH101 she failed: capped at B+)
 ( 4, 1,  4, N'Completed', 0, '2026-01-26T10:00:00+02:00', '2026-01-27T09:00:00+02:00', NULL, 18, 17, NULL, 54, 89, N'AMinus', 3.70, 0, 0, NULL),
 ( 5, 1,  5, N'Completed', 0, '2026-01-26T10:01:00+02:00', '2026-01-27T09:00:00+02:00', NULL, 18, 18, NULL, 57, 93, N'A',      4.00, 0, 0, NULL),
 ( 6, 1,  6, N'Completed', 0, '2026-01-26T10:02:00+02:00', '2026-01-27T09:00:00+02:00', NULL, 20, 10,   10, 57, 97, N'APlus',  4.00, 0, 0, NULL),
 (10, 2,  7, N'Completed', 1, '2026-01-27T11:00:00+02:00', '2026-01-28T09:00:00+02:00', N'Retake MTH101 first.', 14, 15, NULL, 43, 72, N'C', 2.00, 0, 0, N'BPlus'),
 (11, 2,  5, N'Completed', 0, '2026-01-27T11:01:00+02:00', '2026-01-28T09:00:00+02:00', NULL, 11, 12, NULL, 38, 61, N'D',      1.00, 0, 0, NULL),
 (14, 3,  7, N'Completed', 0, '2026-01-28T12:00:00+02:00', '2026-01-28T15:00:00+02:00', NULL, 16, 16, NULL, 49, 81, N'B',      3.00, 0, 0, NULL),
 (16, 4,  4, N'Completed', 0, '2026-01-29T09:00:00+02:00', '2026-01-29T12:00:00+02:00', NULL, 18, 19, NULL, 56, 93, N'A',      4.00, 0, 0, NULL),
 -- Fall 2026: section 8 draft marks (final not entered yet)
 (18, 1,  8, N'Registered', 0, '2026-09-02T10:00:00+02:00', '2026-09-03T09:00:00+02:00', NULL, 16, 17, NULL, NULL, NULL, NULL, NULL, 0, 0, NULL),
 (19, 2,  8, N'Registered', 0, '2026-09-02T11:00:00+02:00', '2026-09-03T09:00:00+02:00', NULL, 14, 14, NULL, NULL, NULL, NULL, NULL, 0, 0, NULL),
 -- section 9 (CSE221, has a practical exam): no marks yet
 (20, 1,  9, N'Registered', 0, '2026-09-02T10:01:00+02:00', '2026-09-03T09:00:00+02:00', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, 0, NULL),
 (21, 2,  9, N'Registered', 0, '2026-09-02T11:01:00+02:00', '2026-09-03T09:00:00+02:00', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, 0, NULL),
 (22, 3,  9, N'Registered', 0, '2026-09-04T12:00:00+02:00', '2026-09-05T09:00:00+02:00', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, 0, NULL),
 -- section 10: submitted (complete marks)
 (23, 1, 10, N'Registered', 0, '2026-09-02T10:02:00+02:00', '2026-09-03T09:00:00+02:00', NULL, 18, 18, NULL, 55, 91, N'AMinus', 3.70, 0, 0, NULL),
 (24, 3, 10, N'Registered', 0, '2026-09-04T12:01:00+02:00', '2026-09-05T09:00:00+02:00', NULL, 14, 14, NULL, 40, 68, N'CMinus', 1.70, 0, 0, NULL),
 (25, 4, 10, N'Registered', 0, '2026-09-05T09:00:00+02:00', '2026-09-05T12:00:00+02:00', NULL, 20, 19, NULL, 57, 96, N'A',      4.00, 0, 0, NULL),
 -- section 11: approved (complete marks); Nour (GPA under 2) retakes CSE101, passed with a D, so the cap is B
 (26, 2, 11, N'Registered', 1, '2026-09-02T11:02:00+02:00', '2026-09-03T09:00:00+02:00', N'Retake approved.', 16, 16, NULL, 50, 82, N'B', 3.00, 0, 0, N'B'),
 (27, 5, 11, N'Registered', 0, '2026-09-06T09:00:00+02:00', '2026-09-06T12:00:00+02:00', NULL, 12, 13, NULL, 38, 63, N'D',      1.00, 0, 0, NULL),
 -- Spring 2027: section 13 is full; enrollment 30 waits for eng.omar (Ahmed's advisor)
 (28, 3, 13, N'Registered',      0, '2026-11-26T10:00:00+02:00', '2026-11-27T09:00:00+02:00', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, 0, NULL),
 (29, 5, 13, N'Registered',      0, '2026-11-26T10:05:00+02:00', '2026-11-27T09:00:00+02:00', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, 0, NULL),
 (30, 3, 14, N'PendingApproval', 0, '2026-11-28T14:00:00+02:00', NULL,                        NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, 0, NULL);
SET IDENTITY_INSERT dbo.Enrollments OFF;

/* ---------------------------------------------------------------- AttendanceRecords (absences in section 9, weeks of Fall 2026) */
INSERT dbo.AttendanceRecords (EnrollmentId, Week, RecordedAt) VALUES
 (21, 1, '2026-09-21T10:00:00+02:00'),
 (21, 2, '2026-09-28T10:00:00+02:00'),
 (21, 3, '2026-10-05T10:00:00+02:00'),   -- Nour: 3 of 15 weeks (20%) - one more bars her from the final
 (22, 2, '2026-09-28T10:00:00+02:00');

/* ---------------------------------------------------------------- WaitlistEntries */
SET IDENTITY_INSERT dbo.WaitlistEntries ON;
INSERT dbo.WaitlistEntries (Id, StudentId, SectionId, JoinedAt, Status, Note) VALUES
 (1, 6, 13, '2026-11-27T08:30:00+02:00', N'Waiting', NULL);
SET IDENTITY_INSERT dbo.WaitlistEntries OFF;

/* ---------------------------------------------------------------- SemesterRecords (GPA history; best attempt counts in the cumulative GPA) */
/* No warning for a student's first semester (bylaw art. 20), so Nour's first warning comes in Spring 2026. */
INSERT dbo.SemesterRecords (StudentId, SemesterId, SemesterGpa, AttemptedHours, EarnedHours, CumulativeGpa, Standing, Level, Warned) VALUES
 (1, 1, 3.71, 8, 8, 3.71, N'Good',      1, 0),
 (1, 2, 3.87, 7, 7, 3.79, N'Good',      1, 0),
 (2, 1, 0.80, 8, 5, 0.80, N'Good',      1, 0),
 (2, 2, 1.50, 6, 6, 1.40, N'Probation', 1, 1),
 (3, 1, 2.70, 3, 3, 2.70, N'Good',      1, 0),
 (3, 2, 3.00, 3, 3, 2.85, N'Good',      1, 0),
 (4, 1, 4.00, 3, 3, 4.00, N'Good',      1, 0),
 (4, 2, 4.00, 3, 3, 4.00, N'Good',      1, 0),
 (6, 1, 3.30, 3, 3, 3.30, N'Good',      1, 0);

/* ---------------------------------------------------------------- Holds */
SET IDENTITY_INSERT dbo.Holds ON;
INSERT dbo.Holds (Id, StudentId, Type, Reason, BlocksRegistration, PlacedAt, PlacedBy, ReleasedAt, ReleasedBy) VALUES
 (1, 6, N'Financial', N'Outstanding tuition balance for Fall 2026.', 1, '2026-10-15T09:00:00+02:00', N'registrar', NULL, NULL),
 (2, 2, N'Library',   N'Overdue library books.',                     0, '2026-03-01T09:00:00+02:00', N'registrar', '2026-03-10T12:00:00+02:00', N'registrar');
SET IDENTITY_INSERT dbo.Holds OFF;

/* ---------------------------------------------------------------- AspNetRoles (the API also creates these at startup if missing) */
INSERT dbo.AspNetRoles (Id, Name, NormalizedName, ConcurrencyStamp)
SELECT v.Id, v.Name, UPPER(v.Name), CONVERT(nvarchar(36), NEWID())
FROM (VALUES (N'role-admin', N'Admin'), (N'role-registrar', N'Registrar'), (N'role-instructor', N'Instructor'), (N'role-student', N'Student')) v(Id, Name)
WHERE NOT EXISTS (SELECT 1 FROM dbo.AspNetRoles r WHERE r.NormalizedName = UPPER(v.Name));

/* ---------------------------------------------------------------- AspNetRoleClaims (not used by the API's checks; example only) */
INSERT dbo.AspNetRoleClaims (RoleId, ClaimType, ClaimValue)
SELECT Id, N'permission', N'grades.publish' FROM dbo.AspNetRoles WHERE NormalizedName = N'REGISTRAR';

/* ---------------------------------------------------------------- AspNetUsers (password for all: Test@12345) */
DECLARE @hash nvarchar(max) = N'AQAAAAIAAYagAAAAEHoc2A/D4bxRLLmcEGof0VQWTnOBUHMcWhReqmZe78X+fMdJiyOrFYKj2w4oz567Tg==';

INSERT dbo.AspNetUsers (Id, DisplayName, StudentId, InstructorId, ExternalSubject, UserName, NormalizedUserName, Email, NormalizedEmail,
                        EmailConfirmed, PasswordHash, SecurityStamp, ConcurrencyStamp, PhoneNumber, PhoneNumberConfirmed, TwoFactorEnabled,
                        LockoutEnd, LockoutEnabled, AccessFailedCount)
SELECT v.Id, v.DisplayName, v.StudentId, v.InstructorId, NULL, v.UserName, UPPER(v.UserName), v.Email, UPPER(v.Email),
       1, @hash, REPLACE(CONVERT(nvarchar(36), NEWID()), N'-', N''), CONVERT(nvarchar(36), NEWID()), NULL, 0, 0,
       NULL, 1, 0
FROM (VALUES
 (N'user-admin',     N'System Administrator', NULL, NULL, N'admin',     N'admin@uni.example.edu'),
 (N'user-registrar', N'Registrar Office',     NULL, NULL, N'registrar', N'registrar@uni.example.edu'),
 (N'user-ahmed',     N'Dr. Ahmed Hassan',     NULL, 1,    N'dr.ahmed',  N'ahmed.hassan@uni.example.edu'),
 (N'user-mona',      N'Dr. Mona Saleh',       NULL, 2,    N'dr.mona',   N'mona.saleh@uni.example.edu'),
 (N'user-omar',      N'Eng. Omar Fathy',      NULL, 3,    N'eng.omar',  N'omar.fathy@uni.example.edu'),
 (N'user-laila',     N'Dr. Laila Mahmoud',    NULL, 4,    N'dr.laila',  N'laila.mahmoud@uni.example.edu'),
 (N'user-karim',     N'Dr. Karim Nabil',      NULL, 5,    N'dr.karim',  N'karim.nabil@uni.example.edu'),
 (N'user-s1',        N'Youssef Ali',          1,    NULL, N'20230001',  N'youssef.ali@student.example.edu'),
 (N'user-s2',        N'Nour Ibrahim',         2,    NULL, N'20230002',  N'nour.ibrahim@student.example.edu'),
 (N'user-s3',        N'Ahmed Samir',          3,    NULL, N'20240001',  N'ahmed.samir@student.example.edu'),
 (N'user-s4',        N'Salma Adel',           4,    NULL, N'20240002',  N'salma.adel@student.example.edu'),
 (N'user-s5',        N'Hana Mostafa',         5,    NULL, N'20250001',  N'hana.mostafa@student.example.edu'),
 (N'user-s6',        N'Mariam Tarek',         6,    NULL, N'20220001',  N'mariam.tarek@student.example.edu')
) v(Id, DisplayName, StudentId, InstructorId, UserName, Email)
WHERE NOT EXISTS (SELECT 1 FROM dbo.AspNetUsers u WHERE u.NormalizedUserName = UPPER(v.UserName) OR u.NormalizedEmail = UPPER(v.Email));

/* ---------------------------------------------------------------- AspNetUserRoles */
INSERT dbo.AspNetUserRoles (UserId, RoleId)
SELECT u.Id, r.Id
FROM (VALUES
 (N'ADMIN', N'ADMIN'), (N'REGISTRAR', N'REGISTRAR'),
 (N'DR.AHMED', N'INSTRUCTOR'), (N'DR.MONA', N'INSTRUCTOR'), (N'ENG.OMAR', N'INSTRUCTOR'), (N'DR.LAILA', N'INSTRUCTOR'), (N'DR.KARIM', N'INSTRUCTOR'),
 (N'20230001', N'STUDENT'), (N'20230002', N'STUDENT'), (N'20240001', N'STUDENT'), (N'20240002', N'STUDENT'), (N'20250001', N'STUDENT'), (N'20220001', N'STUDENT')
) v(UserName, RoleName)
JOIN dbo.AspNetUsers u ON u.NormalizedUserName = v.UserName
JOIN dbo.AspNetRoles r ON r.NormalizedName = v.RoleName
WHERE NOT EXISTS (SELECT 1 FROM dbo.AspNetUserRoles x WHERE x.UserId = u.Id AND x.RoleId = r.Id);

/* ---------------------------------------------------------------- AspNetUserClaims / UserLogins / UserTokens
   ASP.NET Identity tables the API does not read (SSO links accounts through AspNetUsers.ExternalSubject).
   One harmless example row each so every table has data. */
INSERT dbo.AspNetUserClaims (UserId, ClaimType, ClaimValue)
SELECT Id, N'office', N'Building A, room 210' FROM dbo.AspNetUsers WHERE NormalizedUserName = N'DR.AHMED';

INSERT dbo.AspNetUserLogins (LoginProvider, ProviderKey, ProviderDisplayName, UserId)
SELECT N'Microsoft', N'sample-external-key-ahmed', N'University account', Id FROM dbo.AspNetUsers WHERE NormalizedUserName = N'DR.AHMED';

INSERT dbo.AspNetUserTokens (UserId, LoginProvider, Name, Value)
SELECT Id, N'[AspNetUserStore]', N'SampleToken', N'not-a-real-token' FROM dbo.AspNetUsers WHERE NormalizedUserName = N'ADMIN';

/* ---------------------------------------------------------------- Notifications */
INSERT dbo.Notifications (UserId, Title, Body, CreatedAt, ReadAt)
SELECT u.Id, v.Title, v.Body, v.CreatedAt, v.ReadAt
FROM (VALUES
 (N'20230001', N'Grade published: MTH102', N'Your grade in MTH102 Calculus II is A-.',                       CAST('2026-06-20T10:00:00+02:00' AS datetimeoffset), CAST('2026-06-20T18:00:00+02:00' AS datetimeoffset)),
 (N'20230001', N'Registration open: Spring 2027', N'Registration for Spring 2027 is open until 2027-02-10.', CAST('2026-11-25T08:00:00+02:00' AS datetimeoffset), NULL),
 (N'20230002', N'Academic standing changed', N'Your cumulative GPA (1.40) is below 2.00. You have received academic warning number 1.', CAST('2026-06-20T10:00:00+02:00' AS datetimeoffset), NULL),
 (N'20220001', N'Hold placed: Financial', N'A Financial hold was placed on your account: Outstanding tuition balance for Fall 2026.', CAST('2026-10-15T09:00:00+02:00' AS datetimeoffset), NULL),
 (N'ENG.OMAR', N'Registration waiting for approval', N'Ahmed Samir (20240001) asked to enroll in MTH102.',   CAST('2026-11-28T14:00:00+02:00' AS datetimeoffset), NULL),
 (N'DR.LAILA', N'Grades to approve: MTH201 (01)', N'The instructor submitted the grades. Please review and approve or return them.', CAST('2026-11-30T16:00:00+02:00' AS datetimeoffset), NULL)
) v(UserName, Title, Body, CreatedAt, ReadAt)
JOIN dbo.AspNetUsers u ON u.NormalizedUserName = UPPER(v.UserName);

/* ---------------------------------------------------------------- RefreshTokens (hashes of tokens nobody has; both already revoked or expired) */
INSERT dbo.RefreshTokens (UserId, TokenHash, CreatedAt, ExpiresAt, RevokedAt, ReplacedByHash, CreatedByIp)
SELECT Id, N'0000000000000000000000000000000000000000000000000000000000000001', '2026-11-01T09:00:00+02:00', '2026-11-15T09:00:00+02:00', NULL, NULL, N'127.0.0.1'
FROM dbo.AspNetUsers WHERE NormalizedUserName = N'20230001'
UNION ALL
SELECT Id, N'0000000000000000000000000000000000000000000000000000000000000002', '2026-11-20T09:00:00+02:00', '2026-12-04T09:00:00+02:00', '2026-11-21T09:00:00+02:00', NULL, N'127.0.0.1'
FROM dbo.AspNetUsers WHERE NormalizedUserName = N'REGISTRAR';

/* ---------------------------------------------------------------- AuditLog (normally written automatically on every change) */
INSERT dbo.AuditLog (EntityName, EntityKey, Action, Changes, UserId, UserName, Reason, Timestamp) VALUES
 (N'Section',    N'5',  N'Modified', N'{"GradeStatus":{"Old":"Approved","New":"Published"}}', N'user-registrar', N'registrar', NULL, '2026-06-20T10:00:00+02:00'),
 (N'Enrollment', N'11', N'Modified', N'{"Final":{"Old":36,"New":38},"Total":{"Old":59,"New":61},"Letter":{"Old":"F","New":"D"},"GradePoints":{"Old":0.0,"New":1.0}}',
                                                                                                 N'user-registrar', N'registrar', N'Final exam re-marked after the student''s appeal.', '2026-06-25T11:00:00+02:00'),
 (N'Hold',       N'1',  N'Added',    N'{"StudentId":{"Old":null,"New":6},"Type":{"Old":null,"New":"Financial"}}', N'user-registrar', N'registrar', NULL, '2026-10-15T09:00:00+02:00');

/* ---------------------------------------------------------------- OutboxMessages (already delivered, so the dispatcher leaves them alone) */
INSERT dbo.OutboxMessages (Type, Payload, OccurredAt, ProcessedAt, Attempts, LastError) VALUES
 (N'grades.published',   N'{"sectionId":5,"courseCode":"CSE102","semesterId":2,"grades":[{"enrollmentId":5,"studentId":1,"letter":"A","gradePoints":4.0},{"enrollmentId":11,"studentId":2,"letter":"F","gradePoints":0.0}]}',
                         '2026-06-20T10:00:00+02:00', '2026-06-20T10:00:05+02:00', 0, NULL),
 (N'email.send',         N'{"to":"nour.ibrahim@student.example.edu","subject":"Academic standing changed","body":"Your cumulative GPA (1.40) is below 2.00. You have received academic warning number 1."}',
                         '2026-06-20T10:00:00+02:00', '2026-06-20T10:00:07+02:00', 1, NULL),
 (N'enrollment.changed', N'{"studentId":3,"studentNumber":"20240001","sectionId":14,"courseCode":"MTH102","semesterId":4,"status":"PendingApproval"}',
                         '2026-11-28T14:00:00+02:00', '2026-11-28T14:00:03+02:00', 0, NULL);

/* ---------------------------------------------------------------- Logs (API request log, read by Power BI through /odata/Logs) */
INSERT dbo.Logs (Message, MessageTemplate, Level, TimeStamp, Exception, Properties, LogEvent, RequestPath, RequestBody, ResponseBody, UserId, ClientIp, ElapsedMilliseconds) VALUES
 (N'HTTP POST /api/v1/auth/login responded 200 in 85 ms', N'HTTP {Method} {Path} responded {StatusCode} in {Elapsed} ms', N'Information', '2026-12-01T09:00:00+02:00', NULL,
  N'{"StatusCode":200,"TraceIdentifier":"0HN1:00000001","Query":""}', NULL, N'POST /api/v1/auth/login', N'{"userName":"20230001","password":"***"}', N'{"accessToken":"***","refreshToken":"***"}', NULL, N'10.0.0.15', 85),
 (N'HTTP POST /api/v1/students/1/enrollments responded 400 in 42 ms', N'HTTP {Method} {Path} responded {StatusCode} in {Elapsed} ms', N'Warning', '2026-12-01T09:01:00+02:00', NULL,
  N'{"StatusCode":400,"TraceIdentifier":"0HN1:00000002","Query":""}', NULL, N'POST /api/v1/students/1/enrollments', N'{"sectionId":12}', N'{"status":400,"detail":"Prerequisite CSE201 must be passed first."}', N'user-s1', N'10.0.0.15', 42),
 (N'HTTP GET /api/v1/students/1/transcript responded 200 in 31 ms', N'HTTP {Method} {Path} responded {StatusCode} in {Elapsed} ms', N'Information', '2026-12-01T09:02:00+02:00', NULL,
  N'{"StatusCode":200,"TraceIdentifier":"0HN1:00000003","Query":""}', NULL, N'GET /api/v1/students/1/transcript', NULL, NULL, N'user-s1', N'10.0.0.15', 31);

COMMIT TRANSACTION;

PRINT 'Sample data loaded. Sign in with any sample user and the password Test@12345.';
