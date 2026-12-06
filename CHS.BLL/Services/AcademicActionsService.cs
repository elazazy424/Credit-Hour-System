using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Policies;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace CHS.BLL.Services
{
    /// <summary>
    /// Decisions of the institute's board that the registrar records: late and semester withdrawals, accepted absence
    /// excuses, prerequisite waivers, suspensions and the final chance before dismissal.
    /// </summary>
    public interface IAcademicActionsService
    {
        Task<Result<EnrollmentDto>> LateWithdrawAsync(int enrollmentId, LateWithdrawalRequest request, CancellationToken ct = default);
        Task<Result<IReadOnlyList<EnrollmentDto>>> WithdrawSemesterAsync(int studentId, SemesterWithdrawalRequest request, CancellationToken ct = default);
        Task<Result<GradeEntryDto>> ExcuseAbsenceAsync(int enrollmentId, BoardDecisionRequest request, CancellationToken ct = default);

        Task<Result<IReadOnlyList<PrerequisiteWaiverDto>>> GetWaiversAsync(int studentId, CancellationToken ct = default);
        Task<Result<PrerequisiteWaiverDto>> GrantWaiverAsync(int studentId, PrerequisiteWaiverRequest request, string? grantedBy, CancellationToken ct = default);
        Task<Result> RevokeWaiverAsync(int studentId, int waiverId, CancellationToken ct = default);

        Task<Result<IReadOnlyList<SuspensionDto>>> GetSuspensionsAsync(int studentId, CancellationToken ct = default);
        Task<Result<SuspensionDto>> SuspendAsync(int studentId, SuspensionRequest request, string? approvedBy, CancellationToken ct = default);
        Task<Result> CancelSuspensionAsync(int studentId, int suspensionId, CancellationToken ct = default);

        Task<Result<StudentDto>> GrantFinalChanceAsync(int studentId, FinalChanceRequest request, CancellationToken ct = default);
    }

    public sealed class AcademicActionsService : IAcademicActionsService
    {
        /// <summary>Bylaw art. 10: a student's enrollment can be suspended for at most 4 semesters.</summary>
        public const int MaximumSuspensions = 4;

        private readonly AppDbContext db;
        private readonly IAcademicRecordService records;
        private readonly INotificationService notifications;
        private readonly AuditContext audit;
        private readonly TimeProvider clock;

        public AcademicActionsService(AppDbContext db, IAcademicRecordService records, INotificationService notifications,
            AuditContext audit, TimeProvider clock)
        {
            this.db = db;
            this.records = records;
            this.notifications = notifications;
            this.audit = audit;
            this.clock = clock;
        }

        #region Withdrawals
        public async Task<Result<EnrollmentDto>> LateWithdrawAsync(int enrollmentId, LateWithdrawalRequest request, CancellationToken ct = default)
        {
            var enrollment = await db.Enrollments.Include(e => e.Section).ThenInclude(s => s!.Course)
                .FirstOrDefaultAsync(e => e.Id == enrollmentId, ct);
            if (enrollment == null)
                return Result<EnrollmentDto>.NotFound("Enrollment not found.");
            if (enrollment.Status != EnrollmentStatus.Registered)
                return Result<EnrollmentDto>.Conflict($"Only a registered course can be withdrawn from; this one is {enrollment.Status}.");

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            Withdraw(enrollment, request.ExcuseAccepted);
            audit.Reason = request.Reason.Trim();
            await db.SaveChangesAsync(ct);
            await ReleaseSeatsAsync(new[] { enrollment.SectionId }, ct);
            await records.RecalculateAsync(enrollment.StudentId, ct);
            await notifications.NotifyStudentAsync(enrollment.StudentId, $"Withdrawn: {enrollment.Section!.Course!.Code}",
                request.ExcuseAccepted
                    ? $"You were withdrawn from {enrollment.Section.Course.Code}; it shows as W and does not affect your GPA."
                    : $"You were withdrawn from {enrollment.Section.Course.Code} after the deadline without an accepted excuse, so the grade is F.", ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return Result<EnrollmentDto>.Ok(await EnrollmentAsync(enrollment.Id, ct));
        }

        public async Task<Result<IReadOnlyList<EnrollmentDto>>> WithdrawSemesterAsync(int studentId, SemesterWithdrawalRequest request, CancellationToken ct = default)
        {
            if (!await db.Students.AnyAsync(s => s.Id == studentId, ct))
                return Result<IReadOnlyList<EnrollmentDto>>.NotFound("Student not found.");
            if (!await db.Semesters.AnyAsync(s => s.Id == request.SemesterId, ct))
                return Result<IReadOnlyList<EnrollmentDto>>.NotFound("Semester not found.");

            var enrollments = await db.Enrollments
                .Where(e => e.StudentId == studentId && e.Section!.SemesterId == request.SemesterId &&
                            (e.Status == EnrollmentStatus.Registered || e.Status == EnrollmentStatus.PendingApproval))
                .ToListAsync(ct);
            if (enrollments.Count == 0)
                return Result<IReadOnlyList<EnrollmentDto>>.Conflict("The student has no registered courses in this semester.");

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            foreach (var e in enrollments)
            {
                if (e.Status == EnrollmentStatus.PendingApproval)
                {
                    e.Status = EnrollmentStatus.Dropped;
                    e.DecidedAt = clock.GetUtcNow();
                }
                else
                {
                    Withdraw(e, request.ExcuseAccepted);
                }
            }
            audit.Reason = request.Reason.Trim();
            await db.SaveChangesAsync(ct);
            await ReleaseSeatsAsync(enrollments.Select(e => e.SectionId), ct);
            await records.RecalculateAsync(studentId, ct);
            await notifications.NotifyStudentAsync(studentId, "Withdrawn from the semester",
                request.ExcuseAccepted
                    ? "You were withdrawn from all your courses this semester with an accepted excuse; they show as W."
                    : "You were withdrawn from all your courses this semester without an accepted excuse, so each is graded F.", ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            var ids = enrollments.Select(e => e.Id).ToList();
            var list = await RegistrationService.EnrollmentProjection(db.Enrollments.Where(e => ids.Contains(e.Id)).OrderBy(e => e.Section!.Course!.Code))
                .ToListAsync(ct);
            return Result<IReadOnlyList<EnrollmentDto>>.Ok(list.Select(WithDisplayLetter).ToList());
        }

        private void Withdraw(Enrollment e, bool excuseAccepted)
        {
            e.Status = EnrollmentStatus.Withdrawn;
            e.Letter = excuseAccepted ? LetterGrade.W : LetterGrade.F;
            e.GradePoints = excuseAccepted ? null : 0m;
            e.DecidedAt = clock.GetUtcNow();
        }

        /// <summary>Frees the seats (no waitlist promotion: the semester is already under way).</summary>
        private async Task ReleaseSeatsAsync(IEnumerable<int> sectionIds, CancellationToken ct)
        {
            foreach (var sectionId in sectionIds.Distinct())
                await db.Sections.Where(s => s.Id == sectionId && s.EnrolledCount > 0)
                    .ExecuteUpdateAsync(u => u.SetProperty(s => s.EnrolledCount, s => s.EnrolledCount - 1), ct);
        }

        private async Task<EnrollmentDto> EnrollmentAsync(int id, CancellationToken ct) =>
            WithDisplayLetter(await RegistrationService.EnrollmentProjection(db.Enrollments.Where(e => e.Id == id)).FirstAsync(ct));

        private static EnrollmentDto WithDisplayLetter(EnrollmentDto dto) =>
            dto.LetterGrade == null ? dto : dto with { LetterGrade = GradingPolicy.Display(Enum.Parse<LetterGrade>(dto.LetterGrade)) };
        #endregion

        #region Excused absence
        /// <summary>Bylaw art. 18: a student barred for absence who brings an excuse the board accepts gets I instead of F.</summary>
        public async Task<Result<GradeEntryDto>> ExcuseAbsenceAsync(int enrollmentId, BoardDecisionRequest request, CancellationToken ct = default)
        {
            var e = await db.Enrollments.Include(x => x.Section).ThenInclude(s => s!.Course).Include(x => x.Student)
                .FirstOrDefaultAsync(x => x.Id == enrollmentId, ct);
            if (e == null)
                return Result<GradeEntryDto>.NotFound("Enrollment not found.");
            if (!e.ExamBarred)
                return Result<GradeEntryDto>.Conflict("The student is not barred from the final exam.");
            if (e.AbsenceExcused)
                return Result<GradeEntryDto>.Conflict("The excuse was already accepted.");
            if (e.Section!.GradeStatus is GradeStatus.Submitted or GradeStatus.Approved)
                return Result<GradeEntryDto>.Conflict("The grades are with the department head; return them to draft first.");

            e.AbsenceExcused = true;
            GradingService.Calculate(e, e.Section.Course!.HasPracticalExam);
            audit.Reason = request.Reason.Trim();

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.SaveChangesAsync(ct);
            if (e.Status == EnrollmentStatus.Completed)
                await records.RecalculateAsync(e.StudentId, ct);
            await notifications.NotifyStudentAsync(e.StudentId, $"Absence excuse accepted: {e.Section.Course.Code}",
                $"Your excuse was accepted. {e.Section.Course.Code} is recorded as Incomplete (I) and does not affect your GPA.", ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            var absences = await db.AttendanceRecords.CountAsync(a => a.EnrollmentId == e.Id, ct);
            return Result<GradeEntryDto>.Ok(new GradeEntryDto(e.Id, e.StudentId, e.Student!.StudentNumber, e.Student.FullName,
                e.Midterm, e.Coursework, e.PracticalExam, e.Final, e.Total, GradingPolicy.Display(e.Letter), e.GradePoints, absences,
                e.ExamBarred, e.AbsenceExcused, e.GradeCap == null ? null : GradingPolicy.Display(e.GradeCap)));
        }
        #endregion

        #region Prerequisite waivers
        private IQueryable<PrerequisiteWaiverDto> WaiverProjection(IQueryable<PrerequisiteWaiver> source) =>
            source.AsNoTracking().Select(w => new PrerequisiteWaiverDto(w.Id, w.StudentId, w.CourseId, w.Course!.Code,
                w.RequiredCourseId, w.RequiredCourse!.Code, w.Reason, w.GrantedAt, w.GrantedBy));

        public async Task<Result<IReadOnlyList<PrerequisiteWaiverDto>>> GetWaiversAsync(int studentId, CancellationToken ct = default)
        {
            if (!await db.Students.AnyAsync(s => s.Id == studentId, ct))
                return Result<IReadOnlyList<PrerequisiteWaiverDto>>.NotFound("Student not found.");
            return Result<IReadOnlyList<PrerequisiteWaiverDto>>.Ok(
                await WaiverProjection(db.PrerequisiteWaivers.Where(w => w.StudentId == studentId).OrderBy(w => w.Id)).ToListAsync(ct));
        }

        /// <summary>
        /// Bylaw art. 16: the board lets a student take a course together with a prerequisite they failed.
        /// The course's pass is held until the prerequisite is passed.
        /// </summary>
        public async Task<Result<PrerequisiteWaiverDto>> GrantWaiverAsync(int studentId, PrerequisiteWaiverRequest request, string? grantedBy, CancellationToken ct = default)
        {
            if (!await db.Students.AnyAsync(s => s.Id == studentId, ct))
                return Result<PrerequisiteWaiverDto>.NotFound("Student not found.");
            if (!await db.CourseRequisites.AnyAsync(r => r.CourseId == request.CourseId && r.RequiredCourseId == request.RequiredCourseId &&
                                                         r.Type == RequisiteType.Prerequisite, ct))
                return Result<PrerequisiteWaiverDto>.Invalid("That course is not a prerequisite of the course.");

            var attempts = await db.Enrollments
                .Where(e => e.StudentId == studentId && e.Section!.CourseId == request.RequiredCourseId && e.Letter != null &&
                            (e.Status == EnrollmentStatus.Completed || e.Status == EnrollmentStatus.Withdrawn))
                .Select(e => e.Letter).ToListAsync(ct);
            if (attempts.Any(GradingPolicy.IsPassing))
                return Result<PrerequisiteWaiverDto>.Conflict("The student has already passed the prerequisite.");
            if (!attempts.Contains(LetterGrade.F))
                return Result<PrerequisiteWaiverDto>.Invalid("A waiver is for a prerequisite the student has failed.");
            if (await db.PrerequisiteWaivers.AnyAsync(w => w.StudentId == studentId && w.CourseId == request.CourseId &&
                                                           w.RequiredCourseId == request.RequiredCourseId, ct))
                return Result<PrerequisiteWaiverDto>.Conflict("This waiver was already granted.");

            var waiver = new PrerequisiteWaiver
            {
                StudentId = studentId,
                CourseId = request.CourseId,
                RequiredCourseId = request.RequiredCourseId,
                Reason = request.Reason.Trim(),
                GrantedAt = clock.GetUtcNow(),
                GrantedBy = grantedBy
            };
            db.PrerequisiteWaivers.Add(waiver);
            await db.SaveChangesAsync(ct);

            var dto = await WaiverProjection(db.PrerequisiteWaivers.Where(w => w.Id == waiver.Id)).FirstAsync(ct);
            await notifications.NotifyStudentAsync(studentId, $"Prerequisite waived: {dto.CourseCode}",
                $"You can take {dto.CourseCode} in the same semester as {dto.RequiredCourseCode}. Your pass in {dto.CourseCode} is held until you pass {dto.RequiredCourseCode}.", ct);
            await db.SaveChangesAsync(ct);
            return Result<PrerequisiteWaiverDto>.Created(dto);
        }

        public async Task<Result> RevokeWaiverAsync(int studentId, int waiverId, CancellationToken ct = default)
        {
            var waiver = await db.PrerequisiteWaivers.FirstOrDefaultAsync(w => w.Id == waiverId && w.StudentId == studentId, ct);
            if (waiver == null)
                return Result.NotFound("Waiver not found.");

            db.PrerequisiteWaivers.Remove(waiver);
            await db.SaveChangesAsync(ct);
            await records.RecalculateAsync(studentId, ct);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }
        #endregion

        #region Suspensions
        private IQueryable<SuspensionDto> SuspensionProjection(IQueryable<StudentSuspension> source) =>
            source.AsNoTracking().Select(x => new SuspensionDto(x.Id, x.StudentId, x.SemesterId, x.Semester!.Name, x.Reason, x.ApprovedAt, x.ApprovedBy));

        public async Task<Result<IReadOnlyList<SuspensionDto>>> GetSuspensionsAsync(int studentId, CancellationToken ct = default)
        {
            if (!await db.Students.AnyAsync(s => s.Id == studentId, ct))
                return Result<IReadOnlyList<SuspensionDto>>.NotFound("Student not found.");
            return Result<IReadOnlyList<SuspensionDto>>.Ok(await SuspensionProjection(db.StudentSuspensions.Where(x => x.StudentId == studentId)
                .OrderBy(x => x.Semester!.StartDate)).ToListAsync(ct));
        }

        /// <summary>Bylaw art. 10: suspends the student's enrollment for a regular semester, at most 4 in all.</summary>
        public async Task<Result<SuspensionDto>> SuspendAsync(int studentId, SuspensionRequest request, string? approvedBy, CancellationToken ct = default)
        {
            if (!await db.Students.AnyAsync(s => s.Id == studentId, ct))
                return Result<SuspensionDto>.NotFound("Student not found.");
            var semester = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.SemesterId, ct);
            if (semester == null)
                return Result<SuspensionDto>.NotFound("Semester not found.");
            if (semester.Term == Term.Summer)
                return Result<SuspensionDto>.Invalid("Suspensions are for regular (Fall or Spring) semesters.");

            var existing = await db.StudentSuspensions.Where(x => x.StudentId == studentId).Select(x => x.SemesterId).ToListAsync(ct);
            if (existing.Contains(semester.Id))
                return Result<SuspensionDto>.Conflict($"The enrollment is already suspended for {semester.Name}.");
            if (existing.Count >= MaximumSuspensions)
                return Result<SuspensionDto>.Conflict($"The enrollment has already been suspended for {MaximumSuspensions} semesters, the most allowed.");
            if (await db.Enrollments.AnyAsync(e => e.StudentId == studentId && e.Section!.SemesterId == semester.Id &&
                                                   (e.Status == EnrollmentStatus.Registered || e.Status == EnrollmentStatus.PendingApproval), ct))
                return Result<SuspensionDto>.Conflict("The student has courses in this semester; withdraw them from the semester (with the accepted excuse) first.");

            var suspension = new StudentSuspension
            {
                StudentId = studentId,
                SemesterId = semester.Id,
                Reason = request.Reason.Trim(),
                ApprovedAt = clock.GetUtcNow(),
                ApprovedBy = approvedBy
            };
            db.StudentSuspensions.Add(suspension);
            await notifications.NotifyStudentAsync(studentId, $"Enrollment suspended: {semester.Name}",
                $"Your enrollment is suspended for {semester.Name}. This is suspension {existing.Count + 1} of the {MaximumSuspensions} allowed.", ct);
            await db.SaveChangesAsync(ct);
            return Result<SuspensionDto>.Created(await SuspensionProjection(db.StudentSuspensions.Where(x => x.Id == suspension.Id)).FirstAsync(ct));
        }

        public async Task<Result> CancelSuspensionAsync(int studentId, int suspensionId, CancellationToken ct = default)
        {
            var suspension = await db.StudentSuspensions.FirstOrDefaultAsync(x => x.Id == suspensionId && x.StudentId == studentId, ct);
            if (suspension == null)
                return Result.NotFound("Suspension not found.");
            db.StudentSuspensions.Remove(suspension);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }
        #endregion

        #region Final chance
        /// <summary>
        /// Bylaw art. 20: a student facing dismissal who has passed at least 80% of the graduation hours can be given
        /// two more regular semesters and a summer, with the board's approval.
        /// </summary>
        public async Task<Result<StudentDto>> GrantFinalChanceAsync(int studentId, FinalChanceRequest request, CancellationToken ct = default)
        {
            var student = await db.Students.Include(s => s.Program).FirstOrDefaultAsync(s => s.Id == studentId, ct);
            if (student == null)
                return Result<StudentDto>.NotFound("Student not found.");
            var semester = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.SemesterId, ct);
            if (semester == null)
                return Result<StudentDto>.NotFound("Semester not found.");
            if (semester.Term == Term.Summer)
                return Result<StudentDto>.Invalid("The final chance starts with a regular (Fall or Spring) semester.");
            if (student.Standing != AcademicStanding.Dismissed)
                return Result<StudentDto>.Conflict("The final chance is for a student facing dismissal.");
            if (student.FinalChanceFromSemesterId != null)
                return Result<StudentDto>.Conflict("The student has already had the final chance.");
            if (!AcademicStandingPolicy.EligibleForFinalChance(student.EarnedCreditHours, student.Program!.RequiredCreditHours))
                return Result<StudentDto>.Conflict(
                    $"The student has passed {student.EarnedCreditHours} of {student.Program.RequiredCreditHours} hours; the final chance needs at least 80%.");

            student.FinalChanceFromSemesterId = semester.Id;
            if (student.Status == StudentStatus.Dismissed)
                student.Status = StudentStatus.Active;
            audit.Reason = request.Reason.Trim();

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.SaveChangesAsync(ct);
            await records.RecalculateAsync(studentId, ct);
            await notifications.NotifyStudentAsync(studentId, "Final chance granted",
                $"The board gave you a final chance from {semester.Name}: two regular semesters and a summer to meet the graduation requirements.", ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return Result<StudentDto>.Ok(await PeopleService.StudentProjection(db.Students.Where(s => s.Id == studentId)).FirstAsync(ct));
        }
        #endregion
    }
}
