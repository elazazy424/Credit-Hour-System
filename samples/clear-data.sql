/* =====================================================================================
   Credit Hours System - delete ALL data, keep the schema (SQL Server)
   -------------------------------------------------------------------------------------
   DEVELOPMENT / TEST DATABASES ONLY. This permanently deletes every student, grade,
   user account and log row in the database it runs against.

   Use it when sample-data.sql stops with "The database already has academic data",
   usually because the API was started first and added its own demo data.

     1. Stop the API (otherwise it may add demo data again as soon as the tables are empty).
     2. Run this script, then samples/sample-data.sql, against the same database.
     3. Start the API.

   Roles (AspNetRoles) and the migrations history are kept.
   ===================================================================================== */

SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

-- Registration and grades
DELETE FROM dbo.AttendanceRecords;
DELETE FROM dbo.WaitlistEntries;
DELETE FROM dbo.Enrollments;
DELETE FROM dbo.SectionMeetings;
DELETE FROM dbo.Sections;
DELETE FROM dbo.SemesterRecords;
DELETE FROM dbo.Holds;
DELETE FROM dbo.PrerequisiteWaivers;
DELETE FROM dbo.StudentSuspensions;
DELETE FROM dbo.TransferCredits;
DELETE FROM dbo.NonRegistrationWarnings;
DELETE FROM dbo.MinimumLoadExceptions;

-- User accounts (they reference students and instructors)
DELETE FROM dbo.AspNetUserRoles;
DELETE FROM dbo.AspNetUserClaims;
DELETE FROM dbo.AspNetUserLogins;
DELETE FROM dbo.AspNetUserTokens;
DELETE FROM dbo.AspNetRoleClaims;
DELETE FROM dbo.Notifications;
DELETE FROM dbo.RefreshTokens;
DELETE FROM dbo.AspNetUsers;

-- People and catalog
DELETE FROM dbo.Students;
DELETE FROM dbo.StudyPlanCourses;
DELETE FROM dbo.RequirementGroups;
DELETE FROM dbo.CourseRequisites;
DELETE FROM dbo.Programs;
DELETE FROM dbo.Courses;
UPDATE dbo.Departments SET HeadInstructorId = NULL;
DELETE FROM dbo.Instructors;
DELETE FROM dbo.Departments;
DELETE FROM dbo.Faculties;
DELETE FROM dbo.Semesters;
DELETE FROM dbo.Rooms;

-- History and messages
DELETE FROM dbo.AuditLog;
DELETE FROM dbo.OutboxMessages;
DELETE FROM dbo.Logs;

COMMIT TRANSACTION;

PRINT 'All data deleted. Now run samples/sample-data.sql.';
