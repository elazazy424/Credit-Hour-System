using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Policies;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CHS.BLL.Services
{
    public interface IRegistrationService
    {
        Task<Result<RegistrationSummaryDto>> GetSummaryAsync(int studentId, int semesterId, CancellationToken ct = default);
        Task<Result<IReadOnlyList<AvailableSectionDto>>> GetAvailableSectionsAsync(int studentId, int semesterId, CancellationToken ct = default);
        Task<PagedResult<EnrollmentDto>> GetStudentEnrollmentsAsync(int studentId, int? semesterId, PageRequest page, CancellationToken ct = default);
        Task<Result<EnrollOutcomeDto>> EnrollAsync(int studentId, EnrollRequest request, CancellationToken ct = default);

        /// <summary>Drops (before the add/drop deadline, no record) or withdraws (until the withdraw deadline, grade W).</summary>
        Task<Result<EnrollmentDto>> DropAsync(int studentId, int enrollmentId, CancellationToken ct = default);

        Task<PagedResult<EnrollmentDto>> GetPendingApprovalsAsync(int? advisorId, PageRequest page, CancellationToken ct = default);
        Task<Result<EnrollmentDto>> DecideAsync(int enrollmentId, AdvisorDecisionRequest request, CancellationToken ct = default);

        Task<Result<WaitlistEntryDto>> JoinWaitlistAsync(int studentId, int sectionId, CancellationToken ct = default);
        Task<Result> LeaveWaitlistAsync(int studentId, int entryId, CancellationToken ct = default);
        Task<IReadOnlyList<WaitlistEntryDto>> GetStudentWaitlistAsync(int studentId, CancellationToken ct = default);
        Task<IReadOnlyList<WaitlistEntryDto>> GetSectionWaitlistAsync(int sectionId, CancellationToken ct = default);

        Task<IReadOnlyList<EnrollmentDto>> GetRosterAsync(int sectionId, CancellationToken ct = default);
    }

    public sealed class RegistrationService : IRegistrationService
    {
        private static readonly EnrollmentStatus[] ActiveStatuses = { EnrollmentStatus.PendingApproval, EnrollmentStatus.Registered };

        private readonly AppDbContext db;
        private readonly INotificationService notifications;
        private readonly IOutbox outbox;
        private readonly TimeProvider clock;
        private readonly AcademicOptions options;

        public RegistrationService(AppDbContext db, INotificationService notifications, IOutbox outbox, TimeProvider clock, IOptions<AcademicOptions> options)
        {
            this.db = db;
            this.notifications = notifications;
            this.outbox = outbox;
            this.clock = clock;
            this.options = options.Value;
        }

        #region Eligibility model
        private enum ProblemKind { Blocked, Duplicate, Requirement, Full }

        private sealed record Problem(ProblemKind Kind, string Message);

        private sealed record SectionInfo(int Id, int CourseId, string CourseCode, int CreditHours, bool CourseActive,
            int Capacity, int EnrolledCount, List<TimeBlock> Blocks, List<(int CourseId, string Code, RequisiteType Type)> Requisites,
            bool IsCancelled = false, int? MinimumEarnedHours = null, DateTimeOffset? FinalExamAt = null,
            int? ContinuesCourseId = null, string? ContinuesCode = null);

        private sealed class StudentContext
        {
            public required Student Student { get; init; }
            public required Semester Semester { get; init; }
            public required DateOnly Today { get; init; }
            public required HashSet<int> PassedCourseIds { get; init; }
            public required HashSet<int> AttemptedCourseIds { get; init; }
            public required List<(int SectionId, int CourseId, int Hours, string Code, List<TimeBlock> Blocks, DateTimeOffset? FinalExamAt)> Active { get; init; }
            public required List<string> BlockingHolds { get; init; }
            public required int MaximumHours { get; init; }

            /// <summary>Cumulative GPA, or null before the first graded semester.</summary>
            public required decimal? CumulativeGpa { get; init; }
            public required int Level { get; init; }
            public required int RequiredHours { get; init; }

            /// <summary>Graded attempts of each course (completed, or F after a late withdrawal), oldest first.</summary>
            public required Dictionary<int, List<(LetterGrade Letter, decimal Points)>> History { get; init; }

            /// <summary>Study-plan level of each course in the student's program.</summary>
            public required Dictionary<int, int> PlanLevels { get; init; }

            /// <summary>(Course, prerequisite) pairs the board waived for this student.</summary>
            public required HashSet<(int CourseId, int RequiredCourseId)> Waivers { get; init; }

            public required bool Suspended { get; init; }

            /// <summary>Art. 11: warned for not registering in this semester's first two weeks, so no registration this semester.</summary>
            public required bool NotRegisteredWarning { get; init; }

            /// <summary>Art. 2: the "Math 2" course a science-track student must pass before level 2 courses (null when none).</summary>
            public required int? ScienceTrackMathCourseId { get; init; }
            public required string? ScienceTrackMathCode { get; init; }

            /// <summary>Art. 13: the fewest hours the student must hold this semester.</summary>
            public required int MinimumHours { get; init; }

            /// <summary>Hours of improvement retakes (courses already passed with 2 points or more), taken or in progress.</summary>
            public required int ImprovementHours { get; init; }

            /// <summary>Semesters in which each course was passed (for courses that continue another, art. 22).</summary>
            public required Dictionary<int, HashSet<int>> PassedIn { get; init; }

            /// <summary>The regular semester just before this one, or null.</summary>
            public required int? PreviousRegularSemesterId { get; init; }

            public int RegisteredHours => Active.Sum(a => a.Hours);
            public bool RegistrationOpen => Today >= Semester.RegistrationStart && Today <= Semester.RegistrationEnd;
        }

        private async Task<StudentContext?> LoadContextAsync(int studentId, int semesterId, CancellationToken ct)
        {
            var student = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.Id == studentId, ct);
            var semester = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.Id == semesterId, ct);
            if (student == null || semester == null)
                return null;

            var completed = await db.Enrollments.AsNoTracking()
                .Where(e => e.StudentId == studentId &&
                            (e.Status == EnrollmentStatus.Completed || (e.Status == EnrollmentStatus.Withdrawn && e.Letter == LetterGrade.F)))
                .OrderBy(e => e.Section!.Semester!.StartDate)
                .Select(e => new { e.Section!.CourseId, e.Section.SemesterId, e.Section.Course!.CreditHours, e.Letter, e.GradePoints })
                .ToListAsync(ct);

            var active = await db.Enrollments.AsNoTracking()
                .Where(e => e.StudentId == studentId && e.Section!.SemesterId == semesterId && ActiveStatuses.Contains(e.Status))
                .Select(e => new
                {
                    e.SectionId,
                    e.Section!.CourseId,
                    e.Section.Course!.CreditHours,
                    e.Section.Course.Code,
                    e.Section.FinalExamAt,
                    Meetings = e.Section.Meetings.Select(m => new { m.Day, m.StartTime, m.EndTime }).ToList()
                })
                .ToListAsync(ct);

            var holds = await db.Holds.AsNoTracking()
                .Where(h => h.StudentId == studentId && h.ReleasedAt == null && h.BlocksRegistration)
                .Select(h => h.Type.ToString() + ": " + h.Reason)
                .ToListAsync(ct);

            var hasGpa = await db.SemesterRecords.AnyAsync(r => r.StudentId == studentId && r.AttemptedHours > 0, ct);
            var requiredHours = await db.Programs.Where(p => p.Id == student.ProgramId).Select(p => p.RequiredCreditHours).FirstAsync(ct);
            var planLevels = await db.StudyPlanCourses.AsNoTracking().Where(p => p.ProgramId == student.ProgramId)
                .ToDictionaryAsync(p => p.CourseId, p => p.RecommendedLevel, ct);
            var waivers = (await db.PrerequisiteWaivers.AsNoTracking().Where(w => w.StudentId == studentId)
                .Select(w => new { w.CourseId, w.RequiredCourseId }).ToListAsync(ct))
                .Select(w => (w.CourseId, w.RequiredCourseId)).ToHashSet();
            var suspended = await db.StudentSuspensions.AnyAsync(x => x.StudentId == studentId && x.SemesterId == semesterId, ct);
            var notRegistered = await db.NonRegistrationWarnings.AnyAsync(w => w.StudentId == studentId && w.SemesterId == semesterId, ct);
            var exception = await db.MinimumLoadExceptions.AnyAsync(x => x.StudentId == studentId && x.SemesterId == semesterId, ct);
            var transferred = await db.TransferCredits.Where(t => t.StudentId == studentId).Select(t => t.CourseId).ToListAsync(ct);
            var math = student.SecondaryTrack == SecondaryTrack.Science
                ? await db.Programs.Where(p => p.Id == student.ProgramId && p.ScienceTrackMathCourseId != null)
                    .Select(p => new { Id = p.ScienceTrackMathCourseId!.Value, p.ScienceTrackMathCourse!.Code }).FirstOrDefaultAsync(ct)
                : null;

            var history = completed.Where(c => c.Letter != null).GroupBy(c => c.CourseId)
                .ToDictionary(g => g.Key, g => g.Select(c => (c.Letter!.Value, c.GradePoints ?? 0m)).ToList());

            // Improvement hours: every attempt of a course made after it was passed with 2 points or more.
            var improvementHours = 0;
            foreach (var course in completed.Where(c => c.Letter != null).GroupBy(c => c.CourseId))
            {
                var passedWell = false;
                foreach (var attempt in course)
                {
                    if (passedWell)
                        improvementHours += attempt.CreditHours;
                    passedWell |= GradingPolicy.IsPassing(attempt.Letter) && attempt.GradePoints >= 2m;
                }
            }
            improvementHours += active
                .Where(a => history.TryGetValue(a.CourseId, out var h) && h.Any(x => GradingPolicy.IsPassing(x.Item1) && x.Item2 >= 2m))
                .Sum(a => a.CreditHours);

            decimal? gpa = hasGpa ? student.CumulativeGpa : null;
            var previousRegular = await db.Semesters.AsNoTracking()
                .Where(x => x.Term != Term.Summer && x.StartDate < semester.StartDate)
                .OrderByDescending(x => x.StartDate).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);

            return new StudentContext
            {
                Student = student,
                Semester = semester,
                Today = options.Today(clock),
                PassedCourseIds = completed.Where(c => GradingPolicy.IsPassing(c.Letter)).Select(c => c.CourseId).Concat(transferred).ToHashSet(),
                AttemptedCourseIds = completed.Select(c => c.CourseId).ToHashSet(),
                CumulativeGpa = gpa,
                // Art. 28: the level of the semester's academic year; a later year starts from the hours passed by then.
                Level = LevelPolicy.AcademicYearOf(semester.StartDate) > LevelPolicy.AcademicYearOf(options.Today(clock))
                    ? LevelPolicy.For(student.EarnedCreditHours) : student.Level,
                RequiredHours = requiredHours,
                History = history,
                PlanLevels = planLevels,
                Waivers = waivers,
                Suspended = suspended,
                ImprovementHours = improvementHours,
                PassedIn = completed.Where(c => GradingPolicy.IsPassing(c.Letter)).GroupBy(c => c.CourseId)
                    .ToDictionary(g => g.Key, g => g.Select(c => c.SemesterId).ToHashSet()),
                PreviousRegularSemesterId = previousRegular,
                NotRegisteredWarning = notRegistered,
                ScienceTrackMathCourseId = math?.Id,
                ScienceTrackMathCode = math?.Code,
                MinimumHours = CreditHourPolicy.MinimumHoursFor(semester.Term, requiredHours, student.EarnedCreditHours, exception),
                Active = active.Select(a => (a.SectionId, a.CourseId, a.CreditHours, a.Code,
                    a.Meetings.Select(m => new TimeBlock(m.Day, m.StartTime, m.EndTime)).ToList(), a.FinalExamAt)).ToList(),
                BlockingHolds = holds,
                MaximumHours = CreditHourPolicy.MaximumHours(gpa, semester.Term,
                    graduating: CreditHourPolicy.IsGraduating(requiredHours, student.EarnedCreditHours))
            };
        }

        private async Task<List<SectionInfo>> LoadSectionsAsync(IQueryable<Section> sections, CancellationToken ct)
        {
            var rows = await sections.AsNoTracking()
                .Select(s => new
                {
                    s.Id,
                    s.CourseId,
                    s.Course!.Code,
                    s.Course.CreditHours,
                    s.Course.IsActive,
                    s.Capacity,
                    s.EnrolledCount,
                    s.IsCancelled,
                    s.Course.MinimumEarnedHours,
                    s.FinalExamAt,
                    s.Course.ContinuesCourseId,
                    ContinuesCode = s.Course.ContinuesCourse != null ? s.Course.ContinuesCourse.Code : null,
                    Meetings = s.Meetings.Select(m => new { m.Day, m.StartTime, m.EndTime }).ToList(),
                    Requisites = s.Course.Requisites.Select(r => new { r.RequiredCourseId, r.RequiredCourse!.Code, r.Type }).ToList()
                })
                .ToListAsync(ct);

            return rows.Select(r => new SectionInfo(r.Id, r.CourseId, r.Code, r.CreditHours, r.IsActive, r.Capacity, r.EnrolledCount,
                r.Meetings.Select(m => new TimeBlock(m.Day, m.StartTime, m.EndTime)).ToList(),
                r.Requisites.Select(q => (q.RequiredCourseId, q.Code, q.Type)).ToList(), r.IsCancelled, r.MinimumEarnedHours, r.FinalExamAt,
                r.ContinuesCourseId, r.ContinuesCode)).ToList();
        }

        /// <summary>Every reason the student cannot take this section now. Empty means they can.</summary>
        private static List<Problem> Check(StudentContext c, SectionInfo s, bool confirmRetake)
        {
            var problems = new List<Problem>();

            if (c.Student.Status != StudentStatus.Active)
                problems.Add(new(ProblemKind.Blocked, $"Student status is {c.Student.Status}."));
            foreach (var hold in c.BlockingHolds)
                problems.Add(new(ProblemKind.Blocked, $"Registration hold - {hold}"));
            if (c.Suspended)
                problems.Add(new(ProblemKind.Blocked, $"Your enrollment is suspended for {c.Semester.Name}."));
            if (c.NotRegisteredWarning)
                problems.Add(new(ProblemKind.Blocked,
                    $"You didn't register in the first two weeks of {c.Semester.Name}, so you can't register this semester. If you have an excuse, ask the registrar."));
            if (s.IsCancelled)
                problems.Add(new(ProblemKind.Blocked, $"This section of {s.CourseCode} was cancelled: too few students registered."));
            if (!c.RegistrationOpen)
                problems.Add(new(ProblemKind.Blocked,
                    $"Registration for {c.Semester.Name} is open from {c.Semester.RegistrationStart:yyyy-MM-dd} to {c.Semester.RegistrationEnd:yyyy-MM-dd}."));
            if (!s.CourseActive)
                problems.Add(new(ProblemKind.Requirement, $"{s.CourseCode} is not offered any more."));

            if (c.Active.Any(a => a.CourseId == s.CourseId))
                problems.Add(new(ProblemKind.Duplicate, $"Already enrolled in {s.CourseCode} this semester."));
            else if (c.PassedCourseIds.Contains(s.CourseId) && !confirmRetake)
                problems.Add(new(ProblemKind.Requirement, $"{s.CourseCode} is already passed. Set IsRetake to retake it for a better grade."));
            else if (c.PassedCourseIds.Contains(s.CourseId) && ImprovementProblem(c, s) is string improvement)
                problems.Add(new(ProblemKind.Requirement, improvement));

            foreach (var (courseId, code, type) in s.Requisites)
            {
                var takenNow = c.Active.Any(a => a.CourseId == courseId);
                var waived = c.Waivers.Contains((s.CourseId, courseId));
                var satisfied = c.PassedCourseIds.Contains(courseId) ||
                                ((type == RequisiteType.Corequisite || waived) && takenNow);
                if (!satisfied)
                    problems.Add(new(ProblemKind.Requirement,
                        waived ? $"Register {code} first: under the board's waiver you take it in the same semester."
                        : type == RequisiteType.Prerequisite ? $"Prerequisite {code} must be passed first."
                        : $"Corequisite {code} must be passed or taken this semester."));
            }

            if (s.MinimumEarnedHours is int needed && c.Student.EarnedCreditHours < needed)
                problems.Add(new(ProblemKind.Requirement,
                    $"{s.CourseCode} needs {needed} credit hours passed; you have passed {c.Student.EarnedCreditHours}."));

            // Art. 22: the second part of a two-semester course follows the first in the next regular semester.
            if (s.ContinuesCourseId is int firstPart)
            {
                if (c.Semester.Term == Term.Summer)
                    problems.Add(new(ProblemKind.Requirement,
                        $"{s.CourseCode} continues {s.ContinuesCode} over two consecutive regular semesters, so it isn't taken in a summer semester."));
                else if (!(c.PreviousRegularSemesterId is int previous && c.PassedIn.TryGetValue(firstPart, out var passedIn) && passedIn.Contains(previous)))
                    problems.Add(new(ProblemKind.Requirement,
                        $"{s.CourseCode} continues {s.ContinuesCode}: it is taken in the regular semester right after {s.ContinuesCode} is passed (bylaw art. 22)."));
            }

            // Art. 2: science-track students pass "Math 2" before any level 2 (or higher) course.
            if (c.ScienceTrackMathCourseId is int mathId && s.CourseId != mathId && !c.PassedCourseIds.Contains(mathId))
            {
                c.PlanLevels.TryGetValue(s.CourseId, out var planLevel);
                if (LevelPolicy.OfCourse(s.CourseCode, planLevel) >= 2)
                    problems.Add(new(ProblemKind.Requirement,
                        $"Students from the science track must pass {c.ScienceTrackMathCode} before level 2 courses."));
            }

            if (s.FinalExamAt is DateTimeOffset exam &&
                c.Active.FirstOrDefault(a => a.FinalExamAt is DateTimeOffset other && TeachingPolicy.ExamsClash(exam, other)) is { Code: not null } examClash)
                problems.Add(new(ProblemKind.Requirement, $"Final exam clashes with the final exam of {examClash.Code}."));

            if (c.RegisteredHours + s.CreditHours > c.MaximumHours)
                problems.Add(new(ProblemKind.Requirement,
                    $"Would bring you to {c.RegisteredHours + s.CreditHours} credit hours; your maximum this semester is {c.MaximumHours}."));

            foreach (var block in s.Blocks)
            {
                var clash = c.Active.FirstOrDefault(a => a.Blocks.Any(b => b.Overlaps(block)));
                if (clash.Code != null)
                {
                    problems.Add(new(ProblemKind.Requirement, $"Timetable clash with {clash.Code} on {block}."));
                    break;
                }
            }

            if (s.EnrolledCount >= s.Capacity)
                problems.Add(new(ProblemKind.Full, "Section is full. You can join the waitlist."));

            return problems;
        }

        /// <summary>
        /// Bylaw art. 19 for retaking a course already passed. Null when allowed.
        /// GPA below 2: only courses passed with under 2 points, at the student's level or one below.
        /// Otherwise (improvement): only before the graduation requirements are met, within one level of the student's,
        /// and at most 9 hours in all for courses passed with 2 points or more.
        /// </summary>
        private static string? ImprovementProblem(StudentContext c, SectionInfo s)
        {
            var bestPoints = c.History[s.CourseId].Where(a => GradingPolicy.IsPassing(a.Letter)).Max(a => a.Points);
            c.PlanLevels.TryGetValue(s.CourseId, out var planLevel);
            var courseLevel = LevelPolicy.OfCourse(s.CourseCode, planLevel);
            var gpa = c.CumulativeGpa ?? 0m;

            if (gpa < 2m)
            {
                if (bestPoints >= 2m)
                    return $"With a cumulative GPA below 2.00 you can only retake courses passed with under 2 points; {s.CourseCode} was passed with {bestPoints:0.0}.";
                if (courseLevel > c.Level || courseLevel < c.Level - 1)
                    return $"{s.CourseCode} is a level {courseLevel} course; to raise your GPA you can retake courses of level {c.Level} or {Math.Max(1, c.Level - 1)}.";
                return null;
            }

            if (c.Student.EarnedCreditHours >= c.RequiredHours)
                return "You have completed the hours needed to graduate, so courses can no longer be retaken to improve the grade.";
            if (Math.Abs(courseLevel - c.Level) > 1)
                return $"{s.CourseCode} is a level {courseLevel} course; improvement retakes must be within one level of yours ({c.Level}).";
            if (bestPoints >= 2m && c.ImprovementHours + s.CreditHours > RetakePolicy.MaximumImprovementHours)
                return $"Improvement retakes of courses passed with 2 points or more are limited to {RetakePolicy.MaximumImprovementHours} hours; you have used {c.ImprovementHours}.";
            return null;
        }

        /// <summary>The highest letter this attempt can earn (bylaw art. 19), from the student's history of the course.</summary>
        private static LetterGrade? RetakeCap(StudentContext c, int courseId)
        {
            if (!c.History.TryGetValue(courseId, out var attempts))
                return null;
            var passes = attempts.Where(a => GradingPolicy.IsPassing(a.Letter)).ToList();
            if (passes.Count == 0)
                return RetakePolicy.FailedRetakeCap(attempts.Count(a => a.Letter == LetterGrade.F));
            return (c.CumulativeGpa ?? 0m) < 2m && passes.Max(a => a.Points) < 2m ? RetakePolicy.LowPassRetakeCap : null;
        }

        private static Result FailureFrom(List<Problem> problems)
        {
            var message = string.Join(" ", problems.Select(p => p.Message));
            return problems.Any(p => p.Kind == ProblemKind.Duplicate) ? Result.Conflict(message)
                : problems.Any(p => p.Kind == ProblemKind.Blocked) ? Result.Forbidden(message)
                : Result.Invalid(message);
        }
        #endregion

        #region Queries
        internal static IQueryable<EnrollmentDto> EnrollmentProjection(IQueryable<Enrollment> source) =>
            source.AsNoTracking().Select(e => new EnrollmentDto(e.Id, e.StudentId, e.Student!.StudentNumber, e.Student.FullName,
                e.SectionId, e.Section!.Course!.Code, e.Section.Course.Title, e.Section.Course.CreditHours, e.Section.Code,
                e.Section.SemesterId, e.Section.Semester!.Name, e.Status, e.IsRetake, e.RequestedAt, e.AdvisorComment,
                e.Letter == null ? null : e.Letter.ToString()));

        private static EnrollmentDto WithDisplayLetter(EnrollmentDto dto) =>
            dto.LetterGrade == null ? dto : dto with { LetterGrade = GradingPolicy.Display(Enum.Parse<LetterGrade>(dto.LetterGrade)) };

        private async Task<EnrollmentDto> GetEnrollmentDtoAsync(int enrollmentId, CancellationToken ct) =>
            WithDisplayLetter(await EnrollmentProjection(db.Enrollments.Where(e => e.Id == enrollmentId)).FirstAsync(ct));

        public async Task<Result<RegistrationSummaryDto>> GetSummaryAsync(int studentId, int semesterId, CancellationToken ct = default)
        {
            var context = await LoadContextAsync(studentId, semesterId, ct);
            if (context == null)
                return Result<RegistrationSummaryDto>.NotFound("Student or semester not found.");

            var enrollments = (await EnrollmentProjection(db.Enrollments.Where(e => e.StudentId == studentId && e.Section!.SemesterId == semesterId)
                .OrderBy(e => e.Section!.Course!.Code)).ToListAsync(ct)).Select(WithDisplayLetter).ToList();

            return Result<RegistrationSummaryDto>.Ok(new RegistrationSummaryDto(studentId, semesterId, context.Semester.Name,
                context.MaximumHours, context.RegisteredHours, context.RegistrationOpen, context.BlockingHolds, enrollments,
                context.MinimumHours, context.RegisteredHours < context.MinimumHours, context.NotRegisteredWarning));
        }

        public async Task<Result<IReadOnlyList<AvailableSectionDto>>> GetAvailableSectionsAsync(int studentId, int semesterId, CancellationToken ct = default)
        {
            var context = await LoadContextAsync(studentId, semesterId, ct);
            if (context == null)
                return Result<IReadOnlyList<AvailableSectionDto>>.NotFound("Student or semester not found.");

            var sectionQuery = db.Sections.Where(s => s.SemesterId == semesterId && s.Course!.IsActive && !s.IsCancelled);
            var infos = (await LoadSectionsAsync(sectionQuery, ct)).ToDictionary(s => s.Id);
            var dtos = await SchedulingService.SectionProjection(sectionQuery.AsNoTracking().OrderBy(s => s.Course!.Code).ThenBy(s => s.Code)).ToListAsync(ct);

            var result = dtos.Select(dto =>
            {
                var problems = Check(context, infos[dto.Id], confirmRetake: true);
                var canEnroll = problems.Count == 0;
                return new AvailableSectionDto(dto, canEnroll, problems.Select(p => p.Message).ToList());
            }).ToList();

            return Result<IReadOnlyList<AvailableSectionDto>>.Ok(result);
        }

        public async Task<PagedResult<EnrollmentDto>> GetStudentEnrollmentsAsync(int studentId, int? semesterId, PageRequest page, CancellationToken ct = default)
        {
            var query = db.Enrollments.Where(e => e.StudentId == studentId && (semesterId == null || e.Section!.SemesterId == semesterId));
            var paged = await EnrollmentProjection(query.OrderByDescending(e => e.Section!.Semester!.StartDate).ThenBy(e => e.Section!.Course!.Code)).ToPagedAsync(page, ct);
            return paged with { Items = paged.Items.Select(WithDisplayLetter).ToList() };
        }

        public async Task<IReadOnlyList<EnrollmentDto>> GetRosterAsync(int sectionId, CancellationToken ct = default) =>
            (await EnrollmentProjection(db.Enrollments.Where(e => e.SectionId == sectionId &&
                    (e.Status == EnrollmentStatus.Registered || e.Status == EnrollmentStatus.PendingApproval || e.Status == EnrollmentStatus.Completed))
                .OrderBy(e => e.Student!.FullName)).ToListAsync(ct)).Select(WithDisplayLetter).ToList();
        #endregion

        #region Enroll / drop
        public async Task<Result<EnrollOutcomeDto>> EnrollAsync(int studentId, EnrollRequest request, CancellationToken ct = default)
        {
            var semesterId = await db.Sections.Where(s => s.Id == request.SectionId).Select(s => (int?)s.SemesterId).FirstOrDefaultAsync(ct);
            if (semesterId == null)
                return Result<EnrollOutcomeDto>.NotFound("Section not found.");

            var context = await LoadContextAsync(studentId, semesterId.Value, ct);
            if (context == null)
                return Result<EnrollOutcomeDto>.NotFound("Student not found.");

            var section = (await LoadSectionsAsync(db.Sections.Where(s => s.Id == request.SectionId), ct)).Single();
            var problems = Check(context, section, request.IsRetake).Where(p => p.Kind != ProblemKind.Full).ToList();
            if (problems.Count > 0)
                return FailureFrom(problems);

            await using var transaction = await db.Database.BeginTransactionAsync(ct);

            var enrollment = await TryTakeSeatAndEnrollAsync(context, section, ct);
            if (enrollment == null)
                return Result<EnrollOutcomeDto>.Conflict("Section is full. You can join the waitlist.");

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            var message = enrollment.Status == EnrollmentStatus.PendingApproval
                ? "Seat reserved. Waiting for your advisor to approve."
                : "Enrolled successfully.";
            return Result<EnrollOutcomeDto>.Created(new EnrollOutcomeDto(await GetEnrollmentDtoAsync(enrollment.Id, ct), message));
        }

        /// <summary>
        /// Takes a seat with a single conditional UPDATE (so two students can't both get the last seat),
        /// then creates or reuses the enrollment row. Returns null when the section is full. Caller saves.
        /// </summary>
        private async Task<Enrollment?> TryTakeSeatAndEnrollAsync(StudentContext context, SectionInfo section, CancellationToken ct)
        {
            var taken = await db.Sections
                .Where(s => s.Id == section.Id && s.EnrolledCount < s.Capacity)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.EnrolledCount, s => s.EnrolledCount + 1), ct);
            if (taken == 0)
                return null;

            var needsApproval = options.RequireAdvisorApproval && context.Student.AdvisorId != null;
            var enrollment = await db.Enrollments.FirstOrDefaultAsync(e => e.StudentId == context.Student.Id && e.SectionId == section.Id, ct);
            if (enrollment == null)
            {
                enrollment = new Enrollment { StudentId = context.Student.Id, SectionId = section.Id };
                db.Enrollments.Add(enrollment);
            }

            enrollment.Status = needsApproval ? EnrollmentStatus.PendingApproval : EnrollmentStatus.Registered;
            enrollment.IsRetake = context.AttemptedCourseIds.Contains(section.CourseId);
            enrollment.GradeCap = RetakeCap(context, section.CourseId);
            enrollment.RequestedAt = clock.GetUtcNow();
            enrollment.DecidedAt = needsApproval ? null : clock.GetUtcNow();
            enrollment.AdvisorComment = null;
            enrollment.Midterm = enrollment.Coursework = enrollment.PracticalExam = enrollment.Final = enrollment.Total = enrollment.GradePoints = null;
            enrollment.Letter = null;
            enrollment.ExamBarred = false;
            enrollment.AbsenceExcused = false;

            // Stop waiting for other sections of the same course.
            var otherEntries = await db.WaitlistEntries
                .Where(w => w.StudentId == context.Student.Id && w.Status == WaitlistStatus.Waiting &&
                            w.Section!.CourseId == section.CourseId && w.Section.SemesterId == context.Semester.Id)
                .ToListAsync(ct);
            foreach (var entry in otherEntries)
            {
                entry.Status = entry.SectionId == section.Id ? WaitlistStatus.Enrolled : WaitlistStatus.Cancelled;
                entry.Note = entry.SectionId == section.Id ? null : "Enrolled in another section of the course.";
            }

            if (needsApproval)
                await notifications.NotifyInstructorAsync(context.Student.AdvisorId!.Value, "Registration waiting for approval",
                    $"{context.Student.FullName} ({context.Student.StudentNumber}) asked to enroll in {section.CourseCode}.", ct);

            outbox.Add(OutboxTypes.EnrollmentChanged, new
            {
                StudentId = context.Student.Id,
                context.Student.StudentNumber,
                SectionId = section.Id,
                section.CourseCode,
                SemesterId = context.Semester.Id,
                Status = enrollment.Status.ToString()
            });
            return enrollment;
        }

        public async Task<Result<EnrollmentDto>> DropAsync(int studentId, int enrollmentId, CancellationToken ct = default)
        {
            var enrollment = await db.Enrollments
                .Include(e => e.Section).ThenInclude(s => s!.Semester)
                .Include(e => e.Section).ThenInclude(s => s!.Course)
                .FirstOrDefaultAsync(e => e.Id == enrollmentId && e.StudentId == studentId, ct);
            if (enrollment == null)
                return Result<EnrollmentDto>.NotFound("Enrollment not found.");
            if (!ActiveStatuses.Contains(enrollment.Status))
                return Result<EnrollmentDto>.Conflict($"The enrollment is already {enrollment.Status}.");

            var semester = enrollment.Section!.Semester!;
            var today = options.Today(clock);
            if (enrollment.Status == EnrollmentStatus.PendingApproval || today <= semester.AddDropDeadline)
            {
                enrollment.Status = EnrollmentStatus.Dropped;
            }
            else if (today <= semester.WithdrawDeadline)
            {
                // Bylaw art. 14: a withdrawal can't take the student below the minimum load of a regular semester.
                var student = await db.Students.Where(s => s.Id == studentId)
                    .Select(s => new { s.EarnedCreditHours, s.Program!.RequiredCreditHours }).FirstAsync(ct);
                var exception = await db.MinimumLoadExceptions.AnyAsync(x => x.StudentId == studentId && x.SemesterId == semester.Id, ct);
                var minimum = CreditHourPolicy.MinimumHoursFor(semester.Term, student.RequiredCreditHours, student.EarnedCreditHours, exception);
                if (minimum > 0)
                {
                    var registeredHours = await db.Enrollments
                        .Where(e => e.StudentId == studentId && e.Section!.SemesterId == semester.Id && e.Status == EnrollmentStatus.Registered)
                        .SumAsync(e => e.Section!.Course!.CreditHours, ct);
                    var after = registeredHours - enrollment.Section.Course!.CreditHours;
                    if (after < minimum)
                        return Result<EnrollmentDto>.Invalid(
                            $"Withdrawing would leave you with {after} credit hours; the minimum is {minimum}. Ask the registrar if the board allows an exception.");
                }
                enrollment.Status = EnrollmentStatus.Withdrawn;
                enrollment.Letter = LetterGrade.W;
            }
            else
            {
                return Result<EnrollmentDto>.Invalid(
                    $"The withdraw deadline ({semester.WithdrawDeadline:yyyy-MM-dd}) has passed. A late withdrawal is recorded by the registrar: W with an excuse the board accepts, otherwise F.");
            }
            enrollment.DecidedAt = clock.GetUtcNow();

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            outbox.Add(OutboxTypes.EnrollmentChanged, new
            {
                StudentId = studentId,
                SectionId = enrollment.SectionId,
                CourseCode = enrollment.Section.Course!.Code,
                SemesterId = semester.Id,
                Status = enrollment.Status.ToString()
            });
            await db.SaveChangesAsync(ct);
            await ReleaseSeatAsync(enrollment.SectionId, ct);
            await transaction.CommitAsync(ct);

            return Result<EnrollmentDto>.Ok(await GetEnrollmentDtoAsync(enrollment.Id, ct));
        }

        /// <summary>Frees one seat and gives it to the first eligible student on the waitlist.</summary>
        private async Task ReleaseSeatAsync(int sectionId, CancellationToken ct)
        {
            await db.Sections.Where(s => s.Id == sectionId && s.EnrolledCount > 0)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.EnrolledCount, s => s.EnrolledCount - 1), ct);
            await PromoteWaitlistAsync(sectionId, ct);
        }

        private async Task PromoteWaitlistAsync(int sectionId, CancellationToken ct)
        {
            var section = (await LoadSectionsAsync(db.Sections.Where(s => s.Id == sectionId), ct)).Single();
            var semesterId = await db.Sections.Where(s => s.Id == sectionId).Select(s => s.SemesterId).FirstAsync(ct);
            var waiting = await db.WaitlistEntries.Where(w => w.SectionId == sectionId && w.Status == WaitlistStatus.Waiting)
                .OrderBy(w => w.Id).ToListAsync(ct);

            foreach (var entry in waiting)
            {
                var context = await LoadContextAsync(entry.StudentId, semesterId, ct);
                if (context == null)
                    continue;

                var problems = Check(context, section with { EnrolledCount = 0 }, confirmRetake: true)
                    .Where(p => p.Kind != ProblemKind.Full).ToList();
                if (problems.Count > 0)
                {
                    entry.Status = WaitlistStatus.Skipped;
                    entry.Note = string.Join(" ", problems.Select(p => p.Message));
                    await notifications.NotifyStudentAsync(entry.StudentId, $"Waitlist: {section.CourseCode}",
                        $"A seat opened but you could not be enrolled: {entry.Note}", ct);
                    continue;
                }

                var enrollment = await TryTakeSeatAndEnrollAsync(context, section, ct);
                if (enrollment == null)
                    break;

                entry.Status = WaitlistStatus.Enrolled;
                await notifications.NotifyStudentAsync(entry.StudentId, $"Enrolled from the waitlist: {section.CourseCode}",
                    enrollment.Status == EnrollmentStatus.PendingApproval
                        ? "A seat opened and was reserved for you. It is waiting for your advisor's approval."
                        : "A seat opened and you are now enrolled.", ct);
                break;
            }

            await db.SaveChangesAsync(ct);
        }
        #endregion

        #region Advisor approval
        public async Task<PagedResult<EnrollmentDto>> GetPendingApprovalsAsync(int? advisorId, PageRequest page, CancellationToken ct = default)
        {
            var query = db.Enrollments.Where(e => e.Status == EnrollmentStatus.PendingApproval && (advisorId == null || e.Student!.AdvisorId == advisorId));
            return await EnrollmentProjection(query.OrderBy(e => e.Id)).ToPagedAsync(page, ct);
        }

        public async Task<Result<EnrollmentDto>> DecideAsync(int enrollmentId, AdvisorDecisionRequest request, CancellationToken ct = default)
        {
            var enrollment = await db.Enrollments.Include(e => e.Section).ThenInclude(s => s!.Course)
                .FirstOrDefaultAsync(e => e.Id == enrollmentId, ct);
            if (enrollment == null)
                return Result<EnrollmentDto>.NotFound("Enrollment not found.");
            if (enrollment.Status != EnrollmentStatus.PendingApproval)
                return Result<EnrollmentDto>.Conflict($"The enrollment is {enrollment.Status}, not waiting for approval.");

            enrollment.Status = request.Approve ? EnrollmentStatus.Registered : EnrollmentStatus.Rejected;
            enrollment.AdvisorComment = request.Comment?.Trim();
            enrollment.DecidedAt = clock.GetUtcNow();

            var course = enrollment.Section!.Course!.Code;
            await notifications.NotifyStudentAsync(enrollment.StudentId,
                request.Approve ? $"Registration approved: {course}" : $"Registration rejected: {course}",
                string.IsNullOrWhiteSpace(request.Comment) ? "Your advisor reviewed your registration." : $"Advisor comment: {request.Comment}", ct);
            outbox.Add(OutboxTypes.EnrollmentChanged, new
            {
                enrollment.StudentId,
                enrollment.SectionId,
                CourseCode = course,
                Status = enrollment.Status.ToString()
            });

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.SaveChangesAsync(ct);
            if (!request.Approve)
                await ReleaseSeatAsync(enrollment.SectionId, ct);
            await transaction.CommitAsync(ct);

            return Result<EnrollmentDto>.Ok(await GetEnrollmentDtoAsync(enrollment.Id, ct));
        }
        #endregion

        #region Waitlist
        private IQueryable<WaitlistEntryDto> WaitlistProjection(IQueryable<WaitlistEntry> source) =>
            source.AsNoTracking().Select(w => new WaitlistEntryDto(w.Id, w.StudentId, w.Student!.FullName, w.SectionId,
                w.Section!.Course!.Code, w.Section.Code,
                w.Status == WaitlistStatus.Waiting
                    ? db.WaitlistEntries.Count(o => o.SectionId == w.SectionId && o.Status == WaitlistStatus.Waiting && o.Id <= w.Id)
                    : 0,
                w.Status, w.JoinedAt, w.Note));

        public async Task<Result<WaitlistEntryDto>> JoinWaitlistAsync(int studentId, int sectionId, CancellationToken ct = default)
        {
            var semesterId = await db.Sections.Where(s => s.Id == sectionId).Select(s => (int?)s.SemesterId).FirstOrDefaultAsync(ct);
            if (semesterId == null)
                return Result<WaitlistEntryDto>.NotFound("Section not found.");

            var context = await LoadContextAsync(studentId, semesterId.Value, ct);
            if (context == null)
                return Result<WaitlistEntryDto>.NotFound("Student not found.");

            var section = (await LoadSectionsAsync(db.Sections.Where(s => s.Id == sectionId), ct)).Single();
            var problems = Check(context, section, confirmRetake: true);
            if (!problems.Any(p => p.Kind == ProblemKind.Full))
                return problems.Count == 0
                    ? Result<WaitlistEntryDto>.Conflict("The section has free seats. Enroll directly.")
                    : FailureFrom(problems);

            problems.RemoveAll(p => p.Kind == ProblemKind.Full);
            if (problems.Count > 0)
                return FailureFrom(problems);

            if (await db.WaitlistEntries.AnyAsync(w => w.StudentId == studentId && w.SectionId == sectionId && w.Status == WaitlistStatus.Waiting, ct))
                return Result<WaitlistEntryDto>.Conflict("Already on the waitlist for this section.");

            var entry = new WaitlistEntry { StudentId = studentId, SectionId = sectionId, JoinedAt = clock.GetUtcNow() };
            db.WaitlistEntries.Add(entry);
            await db.SaveChangesAsync(ct);
            return Result<WaitlistEntryDto>.Created(await WaitlistProjection(db.WaitlistEntries.Where(w => w.Id == entry.Id)).FirstAsync(ct));
        }

        public async Task<Result> LeaveWaitlistAsync(int studentId, int entryId, CancellationToken ct = default)
        {
            var entry = await db.WaitlistEntries.FirstOrDefaultAsync(w => w.Id == entryId && w.StudentId == studentId, ct);
            if (entry == null)
                return Result.NotFound("Waitlist entry not found.");
            if (entry.Status != WaitlistStatus.Waiting)
                return Result.Conflict($"The entry is already {entry.Status}.");

            entry.Status = WaitlistStatus.Cancelled;
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }

        public async Task<IReadOnlyList<WaitlistEntryDto>> GetStudentWaitlistAsync(int studentId, CancellationToken ct = default) =>
            await WaitlistProjection(db.WaitlistEntries.Where(w => w.StudentId == studentId).OrderByDescending(w => w.Id)).ToListAsync(ct);

        public async Task<IReadOnlyList<WaitlistEntryDto>> GetSectionWaitlistAsync(int sectionId, CancellationToken ct = default) =>
            await WaitlistProjection(db.WaitlistEntries.Where(w => w.SectionId == sectionId && w.Status == WaitlistStatus.Waiting).OrderBy(w => w.Id)).ToListAsync(ct);
        #endregion
    }
}
