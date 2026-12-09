using CHS.DAL.Entities;
using CHS.DAL.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace CHS.DAL
{
    /// <summary>
    /// Single database for accounts (ASP.NET Identity) and academic data, so a login is linked to its
    /// student or instructor record with a real foreign key.
    /// </summary>
    public class AppDbContext : IdentityDbContext<AppUser>
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        protected AppDbContext(DbContextOptions options) : base(options) { }

        public DbSet<Faculty> Faculties => Set<Faculty>();
        public DbSet<Department> Departments => Set<Department>();
        public DbSet<AcademicProgram> Programs => Set<AcademicProgram>();
        public DbSet<StudyPlanCourse> StudyPlanCourses => Set<StudyPlanCourse>();
        public DbSet<ProgramRequirementGroup> RequirementGroups => Set<ProgramRequirementGroup>();
        public DbSet<Course> Courses => Set<Course>();
        public DbSet<CourseRequisite> CourseRequisites => Set<CourseRequisite>();
        public DbSet<Semester> Semesters => Set<Semester>();
        public DbSet<Room> Rooms => Set<Room>();
        public DbSet<Section> Sections => Set<Section>();
        public DbSet<SectionMeeting> SectionMeetings => Set<SectionMeeting>();
        public DbSet<Student> Students => Set<Student>();
        public DbSet<Instructor> Instructors => Set<Instructor>();
        public DbSet<Enrollment> Enrollments => Set<Enrollment>();
        public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
        public DbSet<WaitlistEntry> WaitlistEntries => Set<WaitlistEntry>();
        public DbSet<StudentSemesterRecord> SemesterRecords => Set<StudentSemesterRecord>();
        public DbSet<Hold> Holds => Set<Hold>();
        public DbSet<PrerequisiteWaiver> PrerequisiteWaivers => Set<PrerequisiteWaiver>();
        public DbSet<StudentSuspension> StudentSuspensions => Set<StudentSuspension>();
        public DbSet<TransferCredit> TransferCredits => Set<TransferCredit>();
        public DbSet<NonRegistrationWarning> NonRegistrationWarnings => Set<NonRegistrationWarning>();
        public DbSet<MinimumLoadException> MinimumLoadExceptions => Set<MinimumLoadException>();
        public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
        public DbSet<Notification> Notifications => Set<Notification>();
        public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
        public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
        public DbSet<RequestLog> RequestLogs => Set<RequestLog>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<AppUser>(e =>
            {
                e.Property(u => u.DisplayName).HasMaxLength(200);
                e.Property(u => u.ExternalSubject).HasMaxLength(200);
                e.HasIndex(u => u.StudentId).IsUnique();
                e.HasIndex(u => u.InstructorId).IsUnique();
                e.HasIndex(u => u.ExternalSubject).IsUnique();
                e.HasOne(u => u.Student).WithOne(s => s.User).HasForeignKey<AppUser>(u => u.StudentId).OnDelete(DeleteBehavior.SetNull);
                e.HasOne(u => u.Instructor).WithOne(i => i.User).HasForeignKey<AppUser>(u => u.InstructorId).OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<Faculty>(e =>
            {
                e.Property(f => f.Code).HasMaxLength(10).IsRequired();
                e.Property(f => f.Name).HasMaxLength(200).IsRequired();
                e.HasIndex(f => f.Code).IsUnique();
            });

            builder.Entity<Department>(e =>
            {
                e.Property(d => d.Code).HasMaxLength(10).IsRequired();
                e.Property(d => d.Name).HasMaxLength(200).IsRequired();
                e.HasIndex(d => d.Code).IsUnique();
                e.HasOne(d => d.Faculty).WithMany(f => f.Departments).HasForeignKey(d => d.FacultyId);
                e.HasOne(d => d.HeadInstructor).WithMany().HasForeignKey(d => d.HeadInstructorId);
            });

            builder.Entity<AcademicProgram>(e =>
            {
                e.ToTable("Programs");
                e.Property(p => p.Code).HasMaxLength(20).IsRequired();
                e.Property(p => p.Name).HasMaxLength(200).IsRequired();
                e.Property(p => p.MinimumGraduationGpa).HasPrecision(3, 2);
                e.HasIndex(p => p.Code).IsUnique();
                e.HasOne(p => p.Department).WithMany(d => d.Programs).HasForeignKey(p => p.DepartmentId);
                e.HasOne(p => p.ScienceTrackMathCourse).WithMany().HasForeignKey(p => p.ScienceTrackMathCourseId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<StudyPlanCourse>(e =>
            {
                e.HasKey(s => new { s.ProgramId, s.CourseId });
                e.Property(s => s.Category).HasConversion<string>().HasMaxLength(20);
                e.HasOne(s => s.Program).WithMany(p => p.StudyPlan).HasForeignKey(s => s.ProgramId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(s => s.Course).WithMany().HasForeignKey(s => s.CourseId);
                // Restrict: a second cascade path from the program would be refused by SQL Server; the service clears it first.
                e.HasOne(s => s.RequirementGroup).WithMany().HasForeignKey(s => s.RequirementGroupId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<ProgramRequirementGroup>(e =>
            {
                e.Property(g => g.Name).HasMaxLength(100).IsRequired();
                e.HasIndex(g => new { g.ProgramId, g.Name }).IsUnique();
                e.HasOne(g => g.Program).WithMany(p => p.RequirementGroups).HasForeignKey(g => g.ProgramId).OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<Course>(e =>
            {
                e.Property(c => c.Code).HasMaxLength(10).IsRequired();
                e.Property(c => c.Title).HasMaxLength(200).IsRequired();
                e.Property(c => c.Description).HasMaxLength(2000);
                e.HasIndex(c => c.Code).IsUnique();
                e.HasOne(c => c.Department).WithMany(d => d.Courses).HasForeignKey(c => c.DepartmentId);
                e.HasOne(c => c.ContinuesCourse).WithMany().HasForeignKey(c => c.ContinuesCourseId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<CourseRequisite>(e =>
            {
                e.HasKey(r => new { r.CourseId, r.RequiredCourseId });
                e.Property(r => r.Type).HasConversion<string>().HasMaxLength(20);
                e.HasOne(r => r.Course).WithMany(c => c.Requisites).HasForeignKey(r => r.CourseId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(r => r.RequiredCourse).WithMany().HasForeignKey(r => r.RequiredCourseId);
            });

            builder.Entity<Semester>(e =>
            {
                e.Property(s => s.Name).HasMaxLength(50).IsRequired();
                e.Property(s => s.Term).HasConversion<string>().HasMaxLength(10);
                e.HasIndex(s => s.Name).IsUnique();
                e.HasIndex(s => new { s.Year, s.Term }).IsUnique();
            });

            builder.Entity<Room>(e =>
            {
                e.Property(r => r.Name).HasMaxLength(50).IsRequired();
                e.Property(r => r.Building).HasMaxLength(100);
                e.Property(r => r.Type).HasConversion<string>().HasMaxLength(20);
                e.HasIndex(r => r.Name).IsUnique();
            });

            builder.Entity<Section>(e =>
            {
                e.Property(s => s.Code).HasMaxLength(10).IsRequired();
                e.Property(s => s.GradeStatus).HasConversion<string>().HasMaxLength(20);
                e.Property(s => s.DeliveryMode).HasConversion<string>().HasMaxLength(20);
                e.Property(s => s.RowVersion).IsRowVersion();
                e.HasIndex(s => new { s.CourseId, s.SemesterId, s.Code }).IsUnique();
                e.HasIndex(s => s.SemesterId);
                e.HasOne(s => s.Course).WithMany(c => c.Sections).HasForeignKey(s => s.CourseId);
                e.HasOne(s => s.Semester).WithMany(m => m.Sections).HasForeignKey(s => s.SemesterId);
                e.ToTable(t => t.HasCheckConstraint("CK_Sections_Capacity", "[EnrolledCount] >= 0 AND [EnrolledCount] <= [Capacity]"));
            });

            builder.Entity<SectionMeeting>(e =>
            {
                e.Property(m => m.Type).HasConversion<string>().HasMaxLength(20);
                // Day stays numeric (Sunday = 0) so timetables sort in week order.
                e.HasIndex(m => new { m.InstructorId, m.Day });
                e.HasIndex(m => new { m.RoomId, m.Day });
                e.HasOne(m => m.Section).WithMany(s => s.Meetings).HasForeignKey(m => m.SectionId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(m => m.Room).WithMany().HasForeignKey(m => m.RoomId);
                e.HasOne(m => m.Instructor).WithMany(i => i.Meetings).HasForeignKey(m => m.InstructorId);
                e.ToTable(t => t.HasCheckConstraint("CK_SectionMeetings_Time", "[EndTime] > [StartTime]"));
            });

            builder.Entity<Student>(e =>
            {
                e.Property(s => s.StudentNumber).HasMaxLength(20).IsRequired();
                e.Property(s => s.FullName).HasMaxLength(200).IsRequired();
                e.Property(s => s.Email).HasMaxLength(256).IsRequired();
                e.Property(s => s.NationalId).HasMaxLength(30);
                e.Property(s => s.Phone).HasMaxLength(30);
                e.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
                e.Property(s => s.Standing).HasConversion<string>().HasMaxLength(20);
                e.Property(s => s.SecondaryTrack).HasConversion<string>().HasMaxLength(20);
                e.Property(s => s.CumulativeGpa).HasPrecision(4, 2);
                e.HasIndex(s => s.StudentNumber).IsUnique();
                e.HasIndex(s => s.Email).IsUnique();
                e.HasIndex(s => s.AdvisorId);
                e.HasOne(s => s.Program).WithMany(p => p.Students).HasForeignKey(s => s.ProgramId);
                e.HasOne(s => s.Advisor).WithMany(i => i.Advisees).HasForeignKey(s => s.AdvisorId);
                e.HasOne(s => s.FinalChanceFromSemester).WithMany().HasForeignKey(s => s.FinalChanceFromSemesterId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<PrerequisiteWaiver>(e =>
            {
                e.Property(w => w.Reason).HasMaxLength(500).IsRequired();
                e.Property(w => w.GrantedBy).HasMaxLength(256);
                e.HasIndex(w => new { w.StudentId, w.CourseId, w.RequiredCourseId }).IsUnique();
                e.HasOne(w => w.Student).WithMany(s => s.PrerequisiteWaivers).HasForeignKey(w => w.StudentId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(w => w.Course).WithMany().HasForeignKey(w => w.CourseId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(w => w.RequiredCourse).WithMany().HasForeignKey(w => w.RequiredCourseId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<TransferCredit>(e =>
            {
                e.Property(x => x.Institution).HasMaxLength(200).IsRequired();
                e.Property(x => x.OriginalCourse).HasMaxLength(200).IsRequired();
                e.Property(x => x.Mark).HasPrecision(5, 2);
                e.Property(x => x.Letter).HasConversion<string>().HasMaxLength(10);
                e.Property(x => x.Reason).HasMaxLength(500).IsRequired();
                e.Property(x => x.ApprovedBy).HasMaxLength(256);
                e.HasIndex(x => new { x.StudentId, x.CourseId }).IsUnique();
                e.HasOne(x => x.Student).WithMany(s => s.TransferCredits).HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(x => x.Course).WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
            });
            builder.Entity<NonRegistrationWarning>(e =>
            {
                e.Property(x => x.IssuedBy).HasMaxLength(256);
                e.HasIndex(x => new { x.StudentId, x.SemesterId }).IsUnique();
                e.HasOne(x => x.Student).WithMany(s => s.NonRegistrationWarnings).HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(x => x.Semester).WithMany().HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.Restrict);
            });
            builder.Entity<MinimumLoadException>(e =>
            {
                e.Property(x => x.Reason).HasMaxLength(500).IsRequired();
                e.Property(x => x.ApprovedBy).HasMaxLength(256);
                e.HasIndex(x => new { x.StudentId, x.SemesterId }).IsUnique();
                e.HasOne(x => x.Student).WithMany(s => s.MinimumLoadExceptions).HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(x => x.Semester).WithMany().HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.Restrict);
            });
            builder.Entity<StudentSuspension>(e =>
            {
                e.Property(x => x.Reason).HasMaxLength(500).IsRequired();
                e.Property(x => x.ApprovedBy).HasMaxLength(256);
                e.HasIndex(x => new { x.StudentId, x.SemesterId }).IsUnique();
                e.HasOne(x => x.Student).WithMany(s => s.Suspensions).HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(x => x.Semester).WithMany().HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<Instructor>(e =>
            {
                e.Property(i => i.FullName).HasMaxLength(200).IsRequired();
                e.Property(i => i.Email).HasMaxLength(256).IsRequired();
                e.Property(i => i.Rank).HasConversion<string>().HasMaxLength(30);
                e.HasIndex(i => i.Email).IsUnique();
                e.HasOne(i => i.Department).WithMany(d => d.Instructors).HasForeignKey(i => i.DepartmentId);
            });

            builder.Entity<Enrollment>(e =>
            {
                e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
                e.Property(x => x.Letter).HasConversion<string>().HasMaxLength(10);
                e.Property(x => x.AdvisorComment).HasMaxLength(500);
                e.Property(x => x.Midterm).HasPrecision(5, 2);
                e.Property(x => x.Coursework).HasPrecision(5, 2);
                e.Property(x => x.PracticalExam).HasPrecision(5, 2);
                e.Property(x => x.GradeCap).HasConversion<string>().HasMaxLength(10);
                e.Property(x => x.Final).HasPrecision(5, 2);
                e.Property(x => x.Total).HasPrecision(5, 2);
                e.Property(x => x.GradePoints).HasPrecision(3, 2);
                e.Property(x => x.RowVersion).IsRowVersion();
                e.HasIndex(x => new { x.StudentId, x.SectionId }).IsUnique();
                e.HasIndex(x => new { x.SectionId, x.Status });
                e.HasOne(x => x.Student).WithMany(s => s.Enrollments).HasForeignKey(x => x.StudentId);
                e.HasOne(x => x.Section).WithMany(s => s.Enrollments).HasForeignKey(x => x.SectionId);
            });

            builder.Entity<AttendanceRecord>(e =>
            {
                e.HasKey(a => new { a.EnrollmentId, a.Week });
                e.HasOne(a => a.Enrollment).WithMany(x => x.Absences).HasForeignKey(a => a.EnrollmentId).OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<WaitlistEntry>(e =>
            {
                e.Property(w => w.Status).HasConversion<string>().HasMaxLength(20);
                e.Property(w => w.Note).HasMaxLength(500);
                e.HasIndex(w => new { w.SectionId, w.Status, w.JoinedAt });
                e.HasIndex(w => new { w.StudentId, w.SectionId, w.Status });
                e.HasOne(w => w.Student).WithMany().HasForeignKey(w => w.StudentId);
                e.HasOne(w => w.Section).WithMany(s => s.Waitlist).HasForeignKey(w => w.SectionId);
            });

            builder.Entity<StudentSemesterRecord>(e =>
            {
                e.HasKey(r => new { r.StudentId, r.SemesterId });
                e.Property(r => r.SemesterGpa).HasPrecision(4, 2);
                e.Property(r => r.CumulativeGpa).HasPrecision(4, 2);
                e.Property(r => r.Standing).HasConversion<string>().HasMaxLength(20);
                e.HasOne(r => r.Student).WithMany(s => s.SemesterRecords).HasForeignKey(r => r.StudentId);
                e.HasOne(r => r.Semester).WithMany().HasForeignKey(r => r.SemesterId);
            });

            builder.Entity<Hold>(e =>
            {
                e.Property(h => h.Type).HasConversion<string>().HasMaxLength(20);
                e.Property(h => h.Reason).HasMaxLength(500).IsRequired();
                e.Property(h => h.PlacedBy).HasMaxLength(256);
                e.Property(h => h.ReleasedBy).HasMaxLength(256);
                e.Ignore(h => h.IsActive);
                e.HasIndex(h => new { h.StudentId, h.ReleasedAt });
                e.HasOne(h => h.Student).WithMany(s => s.Holds).HasForeignKey(h => h.StudentId);
            });

            builder.Entity<AuditEntry>(e =>
            {
                e.ToTable("AuditLog");
                e.Property(a => a.EntityName).HasMaxLength(100).IsRequired();
                e.Property(a => a.EntityKey).HasMaxLength(100).IsRequired();
                e.Property(a => a.Action).HasMaxLength(20).IsRequired();
                e.Property(a => a.UserId).HasMaxLength(450);
                e.Property(a => a.UserName).HasMaxLength(256);
                e.Property(a => a.Reason).HasMaxLength(500);
                e.HasIndex(a => new { a.EntityName, a.EntityKey });
                e.HasIndex(a => a.Timestamp);
            });

            builder.Entity<Notification>(e =>
            {
                e.Property(n => n.UserId).HasMaxLength(450).IsRequired();
                e.Property(n => n.Title).HasMaxLength(200).IsRequired();
                e.Property(n => n.Body).HasMaxLength(2000).IsRequired();
                e.HasIndex(n => new { n.UserId, n.ReadAt });
            });

            builder.Entity<RefreshToken>(e =>
            {
                e.Property(t => t.UserId).HasMaxLength(450).IsRequired();
                e.Property(t => t.TokenHash).HasMaxLength(100).IsRequired();
                e.Property(t => t.ReplacedByHash).HasMaxLength(100);
                e.Property(t => t.CreatedByIp).HasMaxLength(50);
                e.HasIndex(t => t.TokenHash).IsUnique();
                e.HasIndex(t => t.UserId);
            });

            builder.Entity<OutboxMessage>(e =>
            {
                e.Property(o => o.Type).HasMaxLength(100).IsRequired();
                e.Property(o => o.LastError).HasMaxLength(2000);
                e.HasIndex(o => o.ProcessedAt);
            });

            builder.Entity<RequestLog>(e =>
            {
                // Kept as "Logs" so the existing Power BI report keeps working.
                e.ToTable("Logs");
                e.Property(l => l.Level).HasMaxLength(20);
                e.Property(l => l.RequestPath).HasMaxLength(500);
                e.Property(l => l.UserId).HasMaxLength(450);
                e.Property(l => l.ClientIp).HasMaxLength(50);
                e.HasIndex(l => l.TimeStamp);
            });

            // Academic records must never disappear through cascading deletes: restrict every
            // relationship between domain entities unless it was explicitly configured above.
            foreach (var fk in builder.Model.GetEntityTypes()
                         .Where(t => t.ClrType.Namespace == typeof(Student).Namespace)
                         .SelectMany(t => t.GetForeignKeys()))
            {
                if (((IConventionForeignKey)fk).GetDeleteBehaviorConfigurationSource() != ConfigurationSource.Explicit)
                    fk.DeleteBehavior = DeleteBehavior.Restrict;
            }
        }
    }
}
