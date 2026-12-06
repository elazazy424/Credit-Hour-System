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
    /// Grade workflow of a section: Draft (instructor) → Submitted → Approved (department head) → Published (registrar).
    /// Published grades are locked; changing one needs a correction with a reason.
    /// </summary>
    public interface IGradingService
    {
        Task<Result<GradeSheetDto>> GetGradeSheetAsync(int sectionId, CancellationToken ct = default);
        Task<Result<GradeSheetDto>> SaveDraftAsync(int sectionId, SaveGradesRequest request, CancellationToken ct = default);
        Task<Result<GradeSheetDto>> SubmitAsync(int sectionId, CancellationToken ct = default);
        Task<Result<GradeSheetDto>> ApproveAsync(int sectionId, CancellationToken ct = default);
        Task<Result<GradeSheetDto>> ReturnAsync(int sectionId, ReturnGradesRequest request, CancellationToken ct = default);
        Task<Result<GradeSheetDto>> PublishAsync(int sectionId, CancellationToken ct = default);
        Task<Result<GradeEntryDto>> CorrectAsync(int enrollmentId, GradeCorrectionRequest request, CancellationToken ct = default);

        Task<Result<IReadOnlyList<AttendanceEntryDto>>> GetAttendanceAsync(int sectionId, CancellationToken ct = default);
        Task<Result<IReadOnlyList<AttendanceEntryDto>>> RecordAbsencesAsync(int sectionId, RecordAbsencesRequest request, CancellationToken ct = default);
    }

    public sealed class GradingService : IGradingService
    {
        private readonly AppDbContext db;
        private readonly IAcademicRecordService records;
        private readonly INotificationService notifications;
        private readonly IOutbox outbox;
        private readonly AuditContext audit;
        private readonly TimeProvider clock;
        private readonly AcademicOptions options;

        public GradingService(AppDbContext db, IAcademicRecordService records, INotificationService notifications, IOutbox outbox,
            AuditContext audit, TimeProvider clock, IOptions<AcademicOptions> options)
        {
            this.db = db;
            this.records = records;
            this.notifications = notifications;
            this.outbox = outbox;
            this.audit = audit;
            this.clock = clock;
            this.options = options.Value;
        }

        private static readonly EnrollmentStatus[] GradedStatuses = { EnrollmentStatus.Registered, EnrollmentStatus.Completed };

        #region Grade sheet
        public async Task<Result<GradeSheetDto>> GetGradeSheetAsync(int sectionId, CancellationToken ct = default)
        {
            var section = await db.Sections.AsNoTracking()
                .Where(s => s.Id == sectionId)
                .Select(s => new { s.Id, s.Course!.Code, s.Course.Title, s.Course.HasPracticalExam, s.Course.IsPassFail, SectionCode = s.Code, SemesterName = s.Semester!.Name, s.GradeStatus })
                .FirstOrDefaultAsync(ct);
            if (section == null)
                return Result<GradeSheetDto>.NotFound("Section not found.");

            var rows = await db.Enrollments.AsNoTracking()
                .Where(e => e.SectionId == sectionId && GradedStatuses.Contains(e.Status))
                .OrderBy(e => e.Student!.FullName)
                .Select(e => new { Enrollment = e, e.Student!.StudentNumber, e.Student.FullName, Absences = e.Absences.Count() })
                .ToListAsync(ct);

            var entries = rows.Select(r => Entry(r.Enrollment, r.StudentNumber, r.FullName, r.Absences)).ToList();

            return Result<GradeSheetDto>.Ok(new GradeSheetDto(section.Id, section.Code, section.Title, section.SectionCode,
                section.SemesterName, section.GradeStatus, section.HasPracticalExam, section.IsPassFail,
                GradeLimitsDto.For(section.HasPracticalExam), entries));
        }

        internal static GradeEntryDto Entry(Enrollment e, string studentNumber, string studentName, int absences) =>
            new(e.Id, e.StudentId, studentNumber, studentName, e.Midterm, e.Coursework, e.PracticalExam, e.Final, e.Total,
                LetterDisplay.Of(e.Letter), e.GradePoints, absences, e.ExamBarred, e.AbsenceExcused, LetterDisplay.Of(e.GradeCap),
                e.MissedFinalExcused, e.IncompleteDeadline);

        internal static void Calculate(Enrollment e, Course course) => Calculate(e, course.HasPracticalExam, course.IsPassFail);

        /// <summary>
        /// Total, letter and points from the components; incomplete components leave the grade empty.
        /// A barred student is F, or I when the board accepted their excuse. A final missed with an accepted excuse is I until
        /// the make-up final (art. 17). A pass/fail course gets P or NP. The enrollment's retake cap limits the letter.
        /// </summary>
        internal static void Calculate(Enrollment e, bool hasPracticalExam, bool passFail = false)
        {
            if ((e.ExamBarred && e.AbsenceExcused) || (e.MissedFinalExcused && e.Final is null))
            {
                e.Total = null;
                e.Letter = LetterGrade.I;
                e.GradePoints = null;
                return;
            }

            if (e.Midterm is null || e.Coursework is null || (hasPracticalExam && e.PracticalExam is null) || (e.Final is null && !e.ExamBarred))
            {
                e.Total = null;
                e.Letter = null;
                e.GradePoints = null;
                return;
            }

            var final = e.ExamBarred ? 0m : e.Final!.Value;
            e.Total = e.Midterm.Value + e.Coursework.Value + (hasPracticalExam ? e.PracticalExam!.Value : 0m) + final;
            if (passFail)
            {
                e.Letter = GradingPolicy.PassFail(e.Total.Value, e.ExamBarred);
                e.GradePoints = null;
                return;
            }
            var (letter, points) = GradingPolicy.ApplyCap(GradingPolicy.Calculate(e.Total.Value, e.ExamBarred), e.GradeCap);
            e.Letter = letter;
            e.GradePoints = points;
        }

        /// <summary>Checks the marks against the course's limits (art. 27). Null when they fit.</summary>
        private static string? CheckLimits(string who, decimal? midterm, decimal? coursework, decimal? practical, decimal? final, bool hasPracticalExam)
        {
            var maxCoursework = GradingPolicy.MaxCoursework(hasPracticalExam);
            if (midterm > GradingPolicy.MaxMidterm)
                return $"{who}: the midterm is out of {GradingPolicy.MaxMidterm}.";
            if (coursework > maxCoursework)
                return $"{who}: continuous assessment is out of {maxCoursework} in this course.";
            if (!hasPracticalExam && practical is not null)
                return $"{who}: this course has no practical exam.";
            if (practical > GradingPolicy.MaxPracticalExam)
                return $"{who}: the practical exam is out of {GradingPolicy.MaxPracticalExam}.";
            if (final > GradingPolicy.MaxFinal)
                return $"{who}: the final is out of {GradingPolicy.MaxFinal}.";
            return null;
        }

        public async Task<Result<GradeSheetDto>> SaveDraftAsync(int sectionId, SaveGradesRequest request, CancellationToken ct = default)
        {
            var section = await db.Sections.Include(s => s.Course).FirstOrDefaultAsync(s => s.Id == sectionId, ct);
            if (section == null)
                return Result<GradeSheetDto>.NotFound("Section not found.");
            if (section.GradeStatus is not (GradeStatus.NotEntered or GradeStatus.Draft))
                return Result<GradeSheetDto>.Conflict($"Grades are {section.GradeStatus} and can no longer be edited.");
            var practical = section.Course!.HasPracticalExam;
            var passFail = section.Course.IsPassFail;

            var duplicates = request.Grades.GroupBy(g => g.EnrollmentId).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (duplicates.Count > 0)
                return Result<GradeSheetDto>.Invalid($"Enrollments listed more than once: {string.Join(", ", duplicates)}.");

            var ids = request.Grades.Select(g => g.EnrollmentId).ToList();
            var enrollments = await db.Enrollments
                .Where(e => e.SectionId == sectionId && ids.Contains(e.Id) && e.Status == EnrollmentStatus.Registered)
                .ToDictionaryAsync(e => e.Id, ct);
            var unknown = ids.Where(id => !enrollments.ContainsKey(id)).ToList();
            if (unknown.Count > 0)
                return Result<GradeSheetDto>.Invalid($"Not registered students of this section: {string.Join(", ", unknown)}.");

            var outOfRange = request.Grades
                .Select(g => CheckLimits($"Enrollment {g.EnrollmentId}", g.Midterm, g.Coursework, g.PracticalExam, g.Final, practical))
                .FirstOrDefault(m => m != null);
            if (outOfRange != null)
                return Result<GradeSheetDto>.Invalid(outOfRange);

            foreach (var input in request.Grades)
            {
                var e = enrollments[input.EnrollmentId];
                e.Midterm = input.Midterm;
                e.Coursework = input.Coursework;
                e.PracticalExam = input.PracticalExam;
                e.Final = e.ExamBarred || e.MissedFinalExcused ? null : input.Final;
                Calculate(e, practical, passFail);
            }

            section.GradeStatus = GradeStatus.Draft;
            await db.SaveChangesAsync(ct);
            return await GetGradeSheetAsync(sectionId, ct);
        }

        public async Task<Result<GradeSheetDto>> SubmitAsync(int sectionId, CancellationToken ct = default)
        {
            var section = await db.Sections.Include(s => s.Course).ThenInclude(c => c!.Department)
                .FirstOrDefaultAsync(s => s.Id == sectionId, ct);
            if (section == null)
                return Result<GradeSheetDto>.NotFound("Section not found.");
            if (section.GradeStatus != GradeStatus.Draft)
                return Result<GradeSheetDto>.Conflict($"Only draft grades can be submitted; they are {section.GradeStatus}.");

            var missing = await db.Enrollments
                .Where(e => e.SectionId == sectionId && e.Status == EnrollmentStatus.Registered && e.Letter == null)
                .Select(e => e.Student!.StudentNumber).ToListAsync(ct);
            if (missing.Count > 0)
                return Result<GradeSheetDto>.Invalid($"Grades are incomplete for: {string.Join(", ", missing)}.");

            if (await db.Enrollments.AnyAsync(e => e.SectionId == sectionId && e.Status == EnrollmentStatus.PendingApproval, ct))
                return Result<GradeSheetDto>.Invalid("Some enrollments are still waiting for advisor approval.");

            section.GradeStatus = GradeStatus.Submitted;
            if (section.Course!.Department!.HeadInstructorId is int head)
                await notifications.NotifyInstructorAsync(head, $"Grades to approve: {section.Course.Code} ({section.Code})",
                    "The instructor submitted the grades. Please review and approve or return them.", ct);

            await db.SaveChangesAsync(ct);
            return await GetGradeSheetAsync(sectionId, ct);
        }

        public async Task<Result<GradeSheetDto>> ApproveAsync(int sectionId, CancellationToken ct = default)
        {
            var section = await db.Sections.FirstOrDefaultAsync(s => s.Id == sectionId, ct);
            if (section == null)
                return Result<GradeSheetDto>.NotFound("Section not found.");
            if (section.GradeStatus != GradeStatus.Submitted)
                return Result<GradeSheetDto>.Conflict($"Only submitted grades can be approved; they are {section.GradeStatus}.");

            section.GradeStatus = GradeStatus.Approved;
            await db.SaveChangesAsync(ct);
            return await GetGradeSheetAsync(sectionId, ct);
        }

        public async Task<Result<GradeSheetDto>> ReturnAsync(int sectionId, ReturnGradesRequest request, CancellationToken ct = default)
        {
            var section = await db.Sections.Include(s => s.Course).Include(s => s.Meetings)
                .FirstOrDefaultAsync(s => s.Id == sectionId, ct);
            if (section == null)
                return Result<GradeSheetDto>.NotFound("Section not found.");
            if (section.GradeStatus is not (GradeStatus.Submitted or GradeStatus.Approved))
                return Result<GradeSheetDto>.Conflict($"Only submitted or approved grades can be returned; they are {section.GradeStatus}.");

            section.GradeStatus = GradeStatus.Draft;
            audit.Reason = request.Comment;
            foreach (var instructorId in section.Meetings.Select(m => m.InstructorId).Distinct())
                await notifications.NotifyInstructorAsync(instructorId, $"Grades returned: {section.Course!.Code} ({section.Code})",
                    $"The grades were returned for changes: {request.Comment}", ct);

            await db.SaveChangesAsync(ct);
            return await GetGradeSheetAsync(sectionId, ct);
        }

        public async Task<Result<GradeSheetDto>> PublishAsync(int sectionId, CancellationToken ct = default)
        {
            var section = await db.Sections.Include(s => s.Course).FirstOrDefaultAsync(s => s.Id == sectionId, ct);
            if (section == null)
                return Result<GradeSheetDto>.NotFound("Section not found.");
            if (section.GradeStatus != GradeStatus.Approved)
                return Result<GradeSheetDto>.Conflict($"Only approved grades can be published; they are {section.GradeStatus}.");

            var enrollments = await db.Enrollments
                .Where(e => e.SectionId == sectionId && e.Status == EnrollmentStatus.Registered).ToListAsync(ct);

            await using var transaction = await db.Database.BeginTransactionAsync(ct);

            section.GradeStatus = GradeStatus.Published;
            foreach (var e in enrollments)
                e.Status = EnrollmentStatus.Completed;
            await db.SaveChangesAsync(ct);

            foreach (var e in enrollments)
            {
                await records.RecalculateAsync(e.StudentId, ct);
                await notifications.NotifyStudentAsync(e.StudentId, $"Grade published: {section.Course!.Code}",
                    $"Your grade in {section.Course.Code} {section.Course.Title} is {GradingPolicy.Display(e.Letter)}.", ct);
            }

            outbox.Add(OutboxTypes.GradesPublished, new
            {
                SectionId = section.Id,
                CourseCode = section.Course!.Code,
                section.SemesterId,
                Grades = enrollments.Select(e => new { EnrollmentId = e.Id, e.StudentId, Letter = GradingPolicy.Display(e.Letter), e.GradePoints })
            });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return await GetGradeSheetAsync(sectionId, ct);
        }

        public async Task<Result<GradeEntryDto>> CorrectAsync(int enrollmentId, GradeCorrectionRequest request, CancellationToken ct = default)
        {
            var e = await db.Enrollments.Include(x => x.Section).ThenInclude(s => s!.Course).Include(x => x.Student)
                .FirstOrDefaultAsync(x => x.Id == enrollmentId, ct);
            if (e == null)
                return Result<GradeEntryDto>.NotFound("Enrollment not found.");
            if (e.Section!.GradeStatus != GradeStatus.Published || e.Status != EnrollmentStatus.Completed)
                return Result<GradeEntryDto>.Conflict("Only published grades are corrected this way. Edit the draft instead.");

            var practical = e.Section.Course!.HasPracticalExam;
            var outOfRange = CheckLimits("Grade", request.Midterm, request.Coursework, request.PracticalExam, request.Final, practical);
            if (outOfRange != null)
                return Result<GradeEntryDto>.Invalid(outOfRange);
            if (practical && request.PracticalExam is null)
                return Result<GradeEntryDto>.Invalid("This course has a practical exam; enter its mark.");

            var previous = GradingPolicy.Display(e.Letter);
            e.Midterm = request.Midterm;
            e.Coursework = request.Coursework;
            e.PracticalExam = practical ? request.PracticalExam : null;
            e.Final = e.ExamBarred || e.MissedFinalExcused ? null : request.Final;
            Calculate(e, e.Section.Course);
            audit.Reason = request.Reason.Trim();

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.SaveChangesAsync(ct);
            await records.RecalculateAsync(e.StudentId, ct);
            await notifications.NotifyStudentAsync(e.StudentId, $"Grade corrected: {e.Section.Course!.Code}",
                $"Your grade changed from {previous} to {GradingPolicy.Display(e.Letter)}. Reason: {request.Reason}", ct);
            outbox.Add(OutboxTypes.GradeCorrected, new
            {
                EnrollmentId = e.Id,
                e.StudentId,
                e.SectionId,
                CourseCode = e.Section.Course.Code,
                PreviousLetter = previous,
                Letter = GradingPolicy.Display(e.Letter),
                e.GradePoints
            });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            var absences = await db.AttendanceRecords.CountAsync(a => a.EnrollmentId == e.Id, ct);
            return Result<GradeEntryDto>.Ok(Entry(e, e.Student!.StudentNumber, e.Student.FullName, absences));
        }
        #endregion

        #region Attendance
        public async Task<Result<IReadOnlyList<AttendanceEntryDto>>> GetAttendanceAsync(int sectionId, CancellationToken ct = default)
        {
            if (!await db.Sections.AnyAsync(s => s.Id == sectionId, ct))
                return Result<IReadOnlyList<AttendanceEntryDto>>.NotFound("Section not found.");

            var rows = await db.Enrollments.AsNoTracking()
                .Where(e => e.SectionId == sectionId && GradedStatuses.Contains(e.Status))
                .OrderBy(e => e.Student!.FullName)
                .Select(e => new { e.Id, e.StudentId, e.Student!.FullName, Weeks = e.Absences.Select(a => a.Week).ToList(), e.ExamBarred })
                .ToListAsync(ct);

            return Result<IReadOnlyList<AttendanceEntryDto>>.Ok(rows.Select(r => new AttendanceEntryDto(r.Id, r.StudentId, r.FullName,
                r.Weeks.Order().ToList(), Percent(r.Weeks.Count), r.ExamBarred)).ToList());
        }

        private decimal Percent(int absences) =>
            options.TeachingWeeks == 0 ? 0m : Math.Round(absences * 100m / options.TeachingWeeks, 1);

        /// <summary>Sets who was absent in one week (students not listed are marked present for that week).</summary>
        public async Task<Result<IReadOnlyList<AttendanceEntryDto>>> RecordAbsencesAsync(int sectionId, RecordAbsencesRequest request, CancellationToken ct = default)
        {
            var section = await db.Sections.Include(s => s.Course).FirstOrDefaultAsync(s => s.Id == sectionId, ct);
            if (section == null)
                return Result<IReadOnlyList<AttendanceEntryDto>>.NotFound("Section not found.");
            if (section.GradeStatus is not (GradeStatus.NotEntered or GradeStatus.Draft))
                return Result<IReadOnlyList<AttendanceEntryDto>>.Conflict("Attendance is locked once grades are submitted.");
            if (request.Week > options.TeachingWeeks)
                return Result<IReadOnlyList<AttendanceEntryDto>>.Invalid($"The semester has {options.TeachingWeeks} teaching weeks.");

            var enrollments = await db.Enrollments.Include(e => e.Absences)
                .Where(e => e.SectionId == sectionId && e.Status == EnrollmentStatus.Registered)
                .ToListAsync(ct);
            var unknown = request.AbsentEnrollmentIds.Except(enrollments.Select(e => e.Id)).ToList();
            if (unknown.Count > 0)
                return Result<IReadOnlyList<AttendanceEntryDto>>.Invalid($"Not registered students of this section: {string.Join(", ", unknown)}.");

            var absent = request.AbsentEnrollmentIds.ToHashSet();
            foreach (var e in enrollments)
            {
                var record = e.Absences.FirstOrDefault(a => a.Week == request.Week);
                if (absent.Contains(e.Id) && record == null)
                    e.Absences.Add(new AttendanceRecord { Week = request.Week, RecordedAt = clock.GetUtcNow() });
                else if (!absent.Contains(e.Id) && record != null)
                    e.Absences.Remove(record);

                var barred = AttendancePolicy.IsBarred(e.Absences.Count, options.TeachingWeeks, options.AbsenceBarPercent);
                if (barred != e.ExamBarred)
                {
                    e.ExamBarred = barred;
                    if (barred)
                        e.Final = null;
                    else
                        e.AbsenceExcused = false;
                    Calculate(e, section.Course!);
                    await notifications.NotifyStudentAsync(e.StudentId,
                        barred ? $"Barred from the final exam: {section.Course!.Code}" : $"Exam bar lifted: {section.Course!.Code}",
                        barred
                            ? $"You have {e.Absences.Count} absences, more than {options.AbsenceBarPercent}% of the semester. You cannot sit the final exam."
                            : "Your attendance record was corrected and you can sit the final exam.", ct);
                }
            }

            await db.SaveChangesAsync(ct);
            return await GetAttendanceAsync(sectionId, ct);
        }
        #endregion
    }
}
