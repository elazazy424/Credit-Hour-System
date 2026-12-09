using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Policies;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CHS.BLL.Services
{
    /// <summary>
    /// The registrar's bylaw duties: incompletes for a missed final and their make-up exams (art. 17), warnings for not
    /// registering (art. 11), exceptions to the minimum load (art. 13), transferred courses (art. 3), cancelling sections
    /// too few students registered for (art. 8) and the graduates' ranking (art. 12).
    /// </summary>
    public interface IRegistrarService
    {
        Task<Result<GradeEntryDto>> RecordMissedFinalAsync(int enrollmentId, MissedFinalRequest request, CancellationToken ct = default);
        Task<Result<GradeEntryDto>> RecordMakeupFinalAsync(int enrollmentId, MakeupFinalRequest request, CancellationToken ct = default);
        Task<IncompleteExpiryDto> ExpireIncompletesAsync(CancellationToken ct = default);

        Task<Result<IReadOnlyList<NonRegistrationWarningDto>>> IssueNonRegistrationWarningsAsync(int semesterId, string? issuedBy, CancellationToken ct = default);
        Task<Result<IReadOnlyList<NonRegistrationWarningDto>>> GetNonRegistrationWarningsAsync(int studentId, CancellationToken ct = default);
        Task<Result> CancelNonRegistrationWarningAsync(int studentId, int warningId, BoardDecisionRequest request, CancellationToken ct = default);

        Task<Result<IReadOnlyList<UnderMinimumLoadDto>>> GetUnderMinimumLoadAsync(int semesterId, CancellationToken ct = default);
        Task<Result<IReadOnlyList<MinimumLoadExceptionDto>>> GetMinimumLoadExceptionsAsync(int studentId, CancellationToken ct = default);
        Task<Result<MinimumLoadExceptionDto>> GrantMinimumLoadExceptionAsync(int studentId, MinimumLoadExceptionRequest request, string? approvedBy, CancellationToken ct = default);
        Task<Result> RevokeMinimumLoadExceptionAsync(int studentId, int exceptionId, CancellationToken ct = default);

        Task<Result<IReadOnlyList<TransferCreditDto>>> GetTransferCreditsAsync(int studentId, CancellationToken ct = default);
        Task<Result<TransferCreditDto>> AddTransferCreditAsync(int studentId, TransferCreditRequest request, string? approvedBy, CancellationToken ct = default);
        Task<Result> RemoveTransferCreditAsync(int studentId, int transferId, CancellationToken ct = default);

        Task<Result<SectionDto>> CancelSectionAsync(int sectionId, CancelSectionRequest request, CancellationToken ct = default);

        Task<Result<IReadOnlyList<RankingEntryDto>>> GetRankingAsync(int programId, CancellationToken ct = default);
    }

    public sealed class RegistrarService : IRegistrarService
    {
        private readonly AppDbContext db;
        private readonly IAcademicRecordService records;
        private readonly INotificationService notifications;
        private readonly AuditContext audit;
        private readonly TimeProvider clock;
        private readonly AcademicOptions options;

        public RegistrarService(AppDbContext db, IAcademicRecordService records, INotificationService notifications, AuditContext audit,
            TimeProvider clock, IOptions<AcademicOptions> options)
        {
            this.db = db;
            this.records = records;
            this.notifications = notifications;
            this.audit = audit;
            this.clock = clock;
            this.options = options.Value;
        }

        private DateOnly Today => options.Today(clock);

        #region Incomplete (art. 17)
        private Task<Enrollment?> LoadEnrollmentAsync(int id, CancellationToken ct) =>
            db.Enrollments.Include(e => e.Student).Include(e => e.Section).ThenInclude(s => s!.Course)
                .Include(e => e.Section).ThenInclude(s => s!.Semester)
                .FirstOrDefaultAsync(e => e.Id == id, ct);

        private async Task<GradeEntryDto> EntryAsync(Enrollment e, CancellationToken ct)
        {
            var absences = await db.Enrollments.Where(x => x.Id == e.Id).Select(x => x.Absences.Count()).FirstAsync(ct);
            return GradingService.Entry(e, e.Student!.StudentNumber, e.Student.FullName, absences);
        }

        /// <summary>
        /// A final missed with an excuse brought within 2 days: I when the student has at least 60% of the coursework marks
        /// (at most 2 incompletes a semester), otherwise W.
        /// </summary>
        public async Task<Result<GradeEntryDto>> RecordMissedFinalAsync(int enrollmentId, MissedFinalRequest request, CancellationToken ct = default)
        {
            var e = await LoadEnrollmentAsync(enrollmentId, ct);
            if (e == null)
                return Result<GradeEntryDto>.NotFound("Enrollment not found.");
            var section = e.Section!;
            if (e.Status != EnrollmentStatus.Registered)
                return Result<GradeEntryDto>.Conflict($"Only a registered course can get an incomplete; this one is {e.Status}.");
            if (section.GradeStatus is GradeStatus.Submitted or GradeStatus.Approved or GradeStatus.Published)
                return Result<GradeEntryDto>.Conflict("The grades of this section were already submitted; return them to the instructor first.");
            if (e.ExamBarred)
                return Result<GradeEntryDto>.Conflict("The student was barred from the final exam; use the absence excuse instead.");
            if (e.MissedFinalExcused)
                return Result<GradeEntryDto>.Conflict("The missed final is already recorded.");
            if (request.ExcuseSubmittedOn < request.ExamDate)
                return Result<GradeEntryDto>.Invalid("The excuse can't come before the exam.");
            if (request.ExcuseSubmittedOn.DayNumber - request.ExamDate.DayNumber > IncompletePolicy.ExcuseDays)
                return Result<GradeEntryDto>.Invalid($"The excuse must be submitted within {IncompletePolicy.ExcuseDays} days of the exam.");

            var maxCoursework = GradingPolicy.MaxMidterm + GradingPolicy.MaxCoursework(section.Course!.HasPracticalExam) +
                                (section.Course.HasPracticalExam ? GradingPolicy.MaxPracticalExam : 0m);
            var coursework = (e.Midterm ?? 0m) + (e.Coursework ?? 0m) + (e.PracticalExam ?? 0m);
            var enough = coursework >= maxCoursework * (decimal)IncompletePolicy.CourseworkShare;

            if (enough)
            {
                var incompletes = await db.Enrollments.CountAsync(x => x.StudentId == e.StudentId && x.Id != e.Id &&
                    x.Section!.SemesterId == section.SemesterId && (x.MissedFinalExcused || x.Letter == LetterGrade.I), ct);
                if (incompletes >= IncompletePolicy.MaximumPerSemester)
                    return Result<GradeEntryDto>.Conflict($"A student can have at most {IncompletePolicy.MaximumPerSemester} incompletes in a semester.");
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            audit.Reason = request.Reason.Trim();
            string body;
            if (enough)
            {
                e.MissedFinalExcused = true;
                e.Final = null;
                e.IncompleteDeadline = IncompletePolicy.Deadline(section.Semester!.Term, section.Semester.Year);
                GradingService.Calculate(e, section.Course);
                body = $"Your excuse for the final exam of {section.Course.Code} was accepted. The course is Incomplete (I) until you sit the make-up final, " +
                       $"by {e.IncompleteDeadline:yyyy-MM-dd}; it counts with your coursework marks from this semester.";
            }
            else
            {
                e.Status = EnrollmentStatus.Withdrawn;
                e.Letter = LetterGrade.W;
                e.Total = e.GradePoints = null;
                e.DecidedAt = clock.GetUtcNow();
                await db.Sections.Where(s => s.Id == section.Id && s.EnrolledCount > 0)
                    .ExecuteUpdateAsync(u => u.SetProperty(s => s.EnrolledCount, s => s.EnrolledCount - 1), ct);
                body = $"Your excuse for the final exam of {section.Course.Code} was accepted, but your coursework marks are under " +
                       $"{IncompletePolicy.CourseworkShare:P0} of the total, so the course is recorded as withdrawn (W).";
            }
            await db.SaveChangesAsync(ct);
            await records.RecalculateAsync(e.StudentId, ct);
            await notifications.NotifyStudentAsync(e.StudentId, $"Missed final: {section.Course.Code}", body, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Result<GradeEntryDto>.Ok(await EntryAsync(e, ct));
        }

        public async Task<Result<GradeEntryDto>> RecordMakeupFinalAsync(int enrollmentId, MakeupFinalRequest request, CancellationToken ct = default)
        {
            var e = await LoadEnrollmentAsync(enrollmentId, ct);
            if (e == null)
                return Result<GradeEntryDto>.NotFound("Enrollment not found.");
            if (!e.MissedFinalExcused || e.Letter != LetterGrade.I)
                return Result<GradeEntryDto>.Conflict("The course is not Incomplete for a missed final.");
            if (e.IncompleteDeadline is DateOnly deadline && Today > deadline)
                return Result<GradeEntryDto>.Conflict($"The make-up final had to be sat by {deadline:yyyy-MM-dd}; the course is now W.");

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            audit.Reason = request.Reason.Trim();
            e.MissedFinalExcused = false;
            e.IncompleteDeadline = null;
            e.Final = request.Final;
            GradingService.Calculate(e, e.Section!.Course!);
            if (e.Letter == null)
                return Result<GradeEntryDto>.Invalid("The coursework marks are not complete, so the grade can't be calculated.");
            await db.SaveChangesAsync(ct);
            await records.RecalculateAsync(e.StudentId, ct);
            await notifications.NotifyStudentAsync(e.StudentId, $"Make-up final: {e.Section!.Course!.Code}",
                $"Your make-up final was recorded. Your grade in {e.Section.Course.Code} is {GradingPolicy.Display(e.Letter)}.", ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Result<GradeEntryDto>.Ok(await EntryAsync(e, ct));
        }

        /// <summary>An incomplete whose make-up final wasn't sat by the end of the next academic year becomes W.</summary>
        public async Task<IncompleteExpiryDto> ExpireIncompletesAsync(CancellationToken ct = default)
        {
            var today = Today;
            var expired = await db.Enrollments.Include(e => e.Section).ThenInclude(s => s!.Course)
                .Where(e => e.MissedFinalExcused && e.Letter == LetterGrade.I && e.IncompleteDeadline != null && e.IncompleteDeadline < today)
                .ToListAsync(ct);
            if (expired.Count == 0)
                return new IncompleteExpiryDto(0);

            audit.Reason = "The make-up final was not sat in time (bylaw art. 17).";
            foreach (var e in expired)
            {
                e.MissedFinalExcused = false;
                e.Letter = LetterGrade.W;
                e.Total = e.GradePoints = null;
                e.Status = EnrollmentStatus.Withdrawn;
            }
            await db.SaveChangesAsync(ct);
            foreach (var e in expired)
            {
                await records.RecalculateAsync(e.StudentId, ct);
                await notifications.NotifyStudentAsync(e.StudentId, $"Incomplete expired: {e.Section!.Course!.Code}",
                    $"You didn't sit the make-up final of {e.Section.Course.Code} by {e.IncompleteDeadline:yyyy-MM-dd}, so the course is now W.", ct);
            }
            await db.SaveChangesAsync(ct);
            return new IncompleteExpiryDto(expired.Count);
        }
        #endregion

        #region Not registering (art. 11)
        private static IQueryable<NonRegistrationWarningDto> WarningProjection(IQueryable<NonRegistrationWarning> source) =>
            source.AsNoTracking().Select(w => new NonRegistrationWarningDto(w.Id, w.StudentId, w.Student!.StudentNumber, w.Student.FullName,
                w.SemesterId, w.Semester!.Name, w.IssuedAt, w.IssuedBy));

        /// <summary>
        /// After the add/drop period of a regular semester: every active student who didn't register (and wasn't suspended)
        /// gets an academic warning and can't register for the semester.
        /// </summary>
        public async Task<Result<IReadOnlyList<NonRegistrationWarningDto>>> IssueNonRegistrationWarningsAsync(int semesterId, string? issuedBy, CancellationToken ct = default)
        {
            var semester = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.Id == semesterId, ct);
            if (semester == null)
                return Result<IReadOnlyList<NonRegistrationWarningDto>>.NotFound("Semester not found.");
            if (semester.Term == Term.Summer)
                return Result<IReadOnlyList<NonRegistrationWarningDto>>.Invalid("Not registering in a summer semester is allowed.");
            if (Today <= semester.AddDropDeadline)
                return Result<IReadOnlyList<NonRegistrationWarningDto>>.Conflict(
                    $"Students can still register until {semester.AddDropDeadline:yyyy-MM-dd}; issue the warnings after that.");

            var latestYear = semester.StartDate.Month >= StudyPeriodPolicy.AdmissionStart(semester.StartDate.Year).Month
                ? semester.StartDate.Year : semester.StartDate.Year - 1;
            var candidates = await db.Students
                .Where(s => s.Status == StudentStatus.Active && !s.IsAuditor && s.AdmissionYear <= latestYear &&
                            !db.StudentSuspensions.Any(x => x.StudentId == s.Id && x.SemesterId == semesterId) &&
                            !db.NonRegistrationWarnings.Any(w => w.StudentId == s.Id && w.SemesterId == semesterId) &&
                            !db.Enrollments.Any(e => e.StudentId == s.Id && e.Section!.SemesterId == semesterId &&
                                                     e.Status != EnrollmentStatus.Dropped && e.Status != EnrollmentStatus.Rejected))
                .Select(s => s.Id).ToListAsync(ct);

            var now = clock.GetUtcNow();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            audit.Reason = $"Did not register in the first two weeks of {semester.Name} (bylaw art. 11).";
            var warnings = candidates.Select(id => new NonRegistrationWarning { StudentId = id, SemesterId = semesterId, IssuedAt = now, IssuedBy = issuedBy }).ToList();
            db.NonRegistrationWarnings.AddRange(warnings);
            await db.SaveChangesAsync(ct);
            foreach (var id in candidates)
            {
                await records.RecalculateAsync(id, ct);
                await notifications.NotifyStudentAsync(id, $"Not registered: {semester.Name}",
                    $"You didn't register in the first two weeks of {semester.Name}, so you can't study this semester and you have received an academic warning. " +
                    "If you have an excuse, take it to the registrar.", ct);
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            var ids = warnings.Select(w => w.Id).ToList();
            return Result<IReadOnlyList<NonRegistrationWarningDto>>.Ok(
                await WarningProjection(db.NonRegistrationWarnings.Where(w => ids.Contains(w.Id)).OrderBy(w => w.Student!.FullName)).ToListAsync(ct));
        }

        public async Task<Result<IReadOnlyList<NonRegistrationWarningDto>>> GetNonRegistrationWarningsAsync(int studentId, CancellationToken ct = default)
        {
            if (!await db.Students.AnyAsync(s => s.Id == studentId, ct))
                return Result<IReadOnlyList<NonRegistrationWarningDto>>.NotFound("Student not found.");
            return Result<IReadOnlyList<NonRegistrationWarningDto>>.Ok(await WarningProjection(
                db.NonRegistrationWarnings.Where(w => w.StudentId == studentId).OrderBy(w => w.Semester!.StartDate)).ToListAsync(ct));
        }

        /// <summary>The board accepted the student's excuse: the warning is removed and the student may register.</summary>
        public async Task<Result> CancelNonRegistrationWarningAsync(int studentId, int warningId, BoardDecisionRequest request, CancellationToken ct = default)
        {
            var warning = await db.NonRegistrationWarnings.FirstOrDefaultAsync(w => w.Id == warningId && w.StudentId == studentId, ct);
            if (warning == null)
                return Result.NotFound("Warning not found.");

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            audit.Reason = request.Reason.Trim();
            db.NonRegistrationWarnings.Remove(warning);
            await db.SaveChangesAsync(ct);
            await records.RecalculateAsync(studentId, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Result.Ok();
        }
        #endregion

        #region Minimum load (art. 13)
        public async Task<Result<IReadOnlyList<UnderMinimumLoadDto>>> GetUnderMinimumLoadAsync(int semesterId, CancellationToken ct = default)
        {
            var semester = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.Id == semesterId, ct);
            if (semester == null)
                return Result<IReadOnlyList<UnderMinimumLoadDto>>.NotFound("Semester not found.");
            if (semester.Term == Term.Summer)
                return Result<IReadOnlyList<UnderMinimumLoadDto>>.Ok(Array.Empty<UnderMinimumLoadDto>());

            var rows = await db.Students.AsNoTracking()
                .Where(s => s.Status == StudentStatus.Active)
                .Select(s => new
                {
                    s.Id, s.StudentNumber, s.FullName, s.EarnedCreditHours, s.Program!.RequiredCreditHours,
                    Hours = db.Enrollments.Where(e => e.StudentId == s.Id && e.Section!.SemesterId == semesterId &&
                                                      (e.Status == EnrollmentStatus.Registered || e.Status == EnrollmentStatus.PendingApproval || e.Status == EnrollmentStatus.Completed))
                        .Sum(e => (int?)e.Section!.Course!.CreditHours) ?? 0,
                    Exception = db.MinimumLoadExceptions.Any(x => x.StudentId == s.Id && x.SemesterId == semesterId)
                })
                .Where(s => s.Hours > 0)
                .ToListAsync(ct);

            return Result<IReadOnlyList<UnderMinimumLoadDto>>.Ok(rows
                .Select(r => new UnderMinimumLoadDto(r.Id, r.StudentNumber, r.FullName, r.Hours,
                    CreditHourPolicy.MinimumHoursFor(semester.Term, r.RequiredCreditHours, r.EarnedCreditHours, r.Exception)))
                .Where(r => r.RegisteredHours < r.MinimumHours)
                .OrderBy(r => r.StudentName).ToList());
        }

        private static IQueryable<MinimumLoadExceptionDto> ExceptionProjection(IQueryable<MinimumLoadException> source) =>
            source.AsNoTracking().Select(x => new MinimumLoadExceptionDto(x.Id, x.StudentId, x.SemesterId, x.Semester!.Name, x.Reason, x.ApprovedAt, x.ApprovedBy));

        public async Task<Result<IReadOnlyList<MinimumLoadExceptionDto>>> GetMinimumLoadExceptionsAsync(int studentId, CancellationToken ct = default)
        {
            if (!await db.Students.AnyAsync(s => s.Id == studentId, ct))
                return Result<IReadOnlyList<MinimumLoadExceptionDto>>.NotFound("Student not found.");
            return Result<IReadOnlyList<MinimumLoadExceptionDto>>.Ok(await ExceptionProjection(
                db.MinimumLoadExceptions.Where(x => x.StudentId == studentId).OrderBy(x => x.Semester!.StartDate)).ToListAsync(ct));
        }

        public async Task<Result<MinimumLoadExceptionDto>> GrantMinimumLoadExceptionAsync(int studentId, MinimumLoadExceptionRequest request, string? approvedBy, CancellationToken ct = default)
        {
            if (!await db.Students.AnyAsync(s => s.Id == studentId, ct))
                return Result<MinimumLoadExceptionDto>.NotFound("Student not found.");
            var semester = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.SemesterId, ct);
            if (semester == null)
                return Result<MinimumLoadExceptionDto>.NotFound("Semester not found.");
            if (semester.Term == Term.Summer)
                return Result<MinimumLoadExceptionDto>.Invalid("Summer semesters have no minimum load.");
            if (await db.MinimumLoadExceptions.AnyAsync(x => x.StudentId == studentId && x.SemesterId == semester.Id, ct))
                return Result<MinimumLoadExceptionDto>.Conflict($"The student already has an exception for {semester.Name}.");

            var exception = new MinimumLoadException
            {
                StudentId = studentId, SemesterId = semester.Id, Reason = request.Reason.Trim(), ApprovedAt = clock.GetUtcNow(), ApprovedBy = approvedBy
            };
            audit.Reason = exception.Reason;
            db.MinimumLoadExceptions.Add(exception);
            await db.SaveChangesAsync(ct);
            return Result<MinimumLoadExceptionDto>.Created(await ExceptionProjection(db.MinimumLoadExceptions.Where(x => x.Id == exception.Id)).FirstAsync(ct));
        }

        public async Task<Result> RevokeMinimumLoadExceptionAsync(int studentId, int exceptionId, CancellationToken ct = default)
        {
            var exception = await db.MinimumLoadExceptions.FirstOrDefaultAsync(x => x.Id == exceptionId && x.StudentId == studentId, ct);
            if (exception == null)
                return Result.NotFound("Exception not found.");
            db.MinimumLoadExceptions.Remove(exception);
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }
        #endregion

        #region Transferred courses (art. 3)
        private static IQueryable<TransferCredit> WithCourse(IQueryable<TransferCredit> source) => source.AsNoTracking().Include(t => t.Course);

        private static TransferCreditDto ToDto(TransferCredit t) =>
            AcademicRecordService.ToDto(t.Id, t.CourseId, t.Course!.Code, t.Course.Title, t.Course.CreditHours, t.Institution, t.OriginalCourse,
                t.Mark, t.Letter, t.Reason, t.ApprovedAt, t.ApprovedBy, t.FromSemesterSystem);

        public async Task<Result<IReadOnlyList<TransferCreditDto>>> GetTransferCreditsAsync(int studentId, CancellationToken ct = default)
        {
            if (!await db.Students.AnyAsync(s => s.Id == studentId, ct))
                return Result<IReadOnlyList<TransferCreditDto>>.NotFound("Student not found.");
            var list = await WithCourse(db.TransferCredits.Where(t => t.StudentId == studentId)).OrderBy(t => t.Course!.Code).ToListAsync(ct);
            return Result<IReadOnlyList<TransferCreditDto>>.Ok(list.Select(ToDto).ToList());
        }

        /// <summary>
        /// Counts a course passed elsewhere, after academic clearing. Not allowed once the student has passed 75% of the
        /// program's hours; the course must have been passed (60 or more, or 50 under the semester system).
        /// </summary>
        public async Task<Result<TransferCreditDto>> AddTransferCreditAsync(int studentId, TransferCreditRequest request, string? approvedBy, CancellationToken ct = default)
        {
            var student = await db.Students.Include(s => s.Program).FirstOrDefaultAsync(s => s.Id == studentId, ct);
            if (student == null)
                return Result<TransferCreditDto>.NotFound("Student not found.");
            var course = await db.Courses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.CourseId, ct);
            if (course == null)
                return Result<TransferCreditDto>.NotFound("Course not found.");
            if (!TransferPolicy.Allowed(student.EarnedCreditHours, student.Program!.RequiredCreditHours))
                return Result<TransferCreditDto>.Invalid(
                    $"The student has passed {student.EarnedCreditHours} of {student.Program.RequiredCreditHours} hours; courses can't be transferred after {TransferPolicy.MaximumHoursShare:P0}.");
            if (await db.TransferCredits.AnyAsync(t => t.StudentId == studentId && t.CourseId == course.Id, ct))
                return Result<TransferCreditDto>.Conflict($"{course.Code} is already transferred.");
            var letter = GradingPolicy.TransferLetter(request.Mark, request.FromSemesterSystem);
            if (!GradingPolicy.IsPassing(letter))
                return Result<TransferCreditDto>.Invalid($"A mark of {request.Mark} is not a pass{(request.FromSemesterSystem ? " under the semester system (50% or more)" : "")}, so the course can't be transferred.");

            var transfer = new TransferCredit
            {
                StudentId = studentId, CourseId = course.Id, Institution = request.Institution.Trim(), OriginalCourse = request.OriginalCourse.Trim(),
                Mark = request.Mark, Letter = letter, FromSemesterSystem = request.FromSemesterSystem, Reason = request.Reason.Trim(),
                ApprovedAt = clock.GetUtcNow(), ApprovedBy = approvedBy
            };
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            audit.Reason = transfer.Reason;
            db.TransferCredits.Add(transfer);
            await db.SaveChangesAsync(ct);
            await records.RecalculateAsync(studentId, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Result<TransferCreditDto>.Created(ToDto(await WithCourse(db.TransferCredits.Where(t => t.Id == transfer.Id)).FirstAsync(ct)));
        }

        public async Task<Result> RemoveTransferCreditAsync(int studentId, int transferId, CancellationToken ct = default)
        {
            var transfer = await db.TransferCredits.FirstOrDefaultAsync(t => t.Id == transferId && t.StudentId == studentId, ct);
            if (transfer == null)
                return Result.NotFound("Transferred course not found.");
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            db.TransferCredits.Remove(transfer);
            await db.SaveChangesAsync(ct);
            await records.RecalculateAsync(studentId, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Result.Ok();
        }
        #endregion

        #region Sections too small (art. 8)
        /// <summary>Cancels a section before any grades are entered: its students are dropped and told to choose another section.</summary>
        public async Task<Result<SectionDto>> CancelSectionAsync(int sectionId, CancelSectionRequest request, CancellationToken ct = default)
        {
            var section = await db.Sections.Include(s => s.Course).FirstOrDefaultAsync(s => s.Id == sectionId, ct);
            if (section == null)
                return Result<SectionDto>.NotFound("Section not found.");
            if (section.IsCancelled)
                return Result<SectionDto>.Conflict("The section is already cancelled.");
            if (section.GradeStatus != GradeStatus.NotEntered)
                return Result<SectionDto>.Conflict("Grades were already entered for this section, so it can't be cancelled.");

            var enrollments = await db.Enrollments
                .Where(e => e.SectionId == sectionId && (e.Status == EnrollmentStatus.Registered || e.Status == EnrollmentStatus.PendingApproval))
                .ToListAsync(ct);
            var waiting = await db.WaitlistEntries.Where(w => w.SectionId == sectionId && w.Status == WaitlistStatus.Waiting).ToListAsync(ct);

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            audit.Reason = request.Reason.Trim();
            var now = clock.GetUtcNow();
            foreach (var e in enrollments)
            {
                e.Status = EnrollmentStatus.Dropped;
                e.DecidedAt = now;
                e.AdvisorComment = "Section cancelled.";
            }
            foreach (var w in waiting)
            {
                w.Status = WaitlistStatus.Cancelled;
                w.Note = "Section cancelled.";
            }
            section.IsCancelled = true;
            section.EnrolledCount = 0;
            var message = $"Section {section.Code} of {section.Course!.Code} {section.Course.Title} was cancelled because too few students registered " +
                          $"(the minimum is {section.MinimumEnrollment}). Please register in another section or course.";
            foreach (var studentId in enrollments.Select(e => e.StudentId).Concat(waiting.Select(w => w.StudentId)).Distinct())
                await notifications.NotifyStudentAsync(studentId, $"Section cancelled: {section.Course.Code}", message, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return Result<SectionDto>.Ok(await SchedulingService.SectionProjection(db.Sections.AsNoTracking().Where(s => s.Id == sectionId)).FirstAsync(ct));
        }
        #endregion

        #region Ranking (art. 12)
        /// <summary>The program's graduates (and students who met the graduation requirements) ordered by cumulative GPA.</summary>
        public async Task<Result<IReadOnlyList<RankingEntryDto>>> GetRankingAsync(int programId, CancellationToken ct = default)
        {
            var program = await db.Programs.AsNoTracking().FirstOrDefaultAsync(p => p.Id == programId, ct);
            if (program == null)
                return Result<IReadOnlyList<RankingEntryDto>>.NotFound("Program not found.");

            var candidates = await db.Students.AsNoTracking()
                .Where(s => s.ProgramId == programId && !s.IsAuditor &&
                            (s.Status == StudentStatus.Graduated || (s.Status == StudentStatus.Active && s.EarnedCreditHours >= program.RequiredCreditHours)))
                .Select(s => new { s.Id, s.StudentNumber, s.FullName, s.AdmissionYear, s.CumulativeGpa, s.EarnedCreditHours, s.Status })
                .ToListAsync(ct);

            var rows = new List<RankingEntryDto>();
            foreach (var s in candidates)
            {
                var auditDto = (await records.GetDegreeAuditAsync(s.Id, ct)).Value;
                var graduated = s.Status == StudentStatus.Graduated;
                if (auditDto == null || (!graduated && !auditDto.EligibleToGraduate))
                    continue;
                rows.Add(new RankingEntryDto(0, s.Id, s.StudentNumber, s.FullName, s.AdmissionYear, s.CumulativeGpa, s.EarnedCreditHours,
                    RatingPolicy.Of(s.CumulativeGpa), auditDto.HonoursEligible, graduated));
            }

            var ranked = rows.OrderByDescending(r => r.CumulativeGpa).ThenBy(r => r.StudentName)
                .Select((r, i) => r with { Rank = i + 1 }).ToList();
            return Result<IReadOnlyList<RankingEntryDto>>.Ok(ranked);
        }
        #endregion
    }
}
