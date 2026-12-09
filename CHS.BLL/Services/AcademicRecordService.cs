using CHS.BLL.Common;
using CHS.BLL.Dtos;
using CHS.BLL.Policies;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CHS.BLL.Services
{
    public interface IAcademicRecordService
    {
        /// <summary>
        /// Rebuilds the student's semester records (GPA, hours, standing) from their graded enrollments
        /// and updates the cached values on the student. The caller saves.
        /// </summary>
        Task RecalculateAsync(int studentId, CancellationToken ct = default);

        Task<Result<TranscriptDto>> GetTranscriptAsync(int studentId, CancellationToken ct = default);
        Task<Result<DegreeAuditDto>> GetDegreeAuditAsync(int studentId, CancellationToken ct = default);
    }

    public sealed class AcademicRecordService : IAcademicRecordService
    {
        private readonly AppDbContext db;
        private readonly INotificationService notifications;
        private readonly TimeProvider clock;
        private readonly AcademicOptions options;

        public AcademicRecordService(AppDbContext db, INotificationService notifications, TimeProvider clock, IOptions<AcademicOptions> options)
        {
            this.db = db;
            this.notifications = notifications;
            this.clock = clock;
            this.options = options.Value;
        }

        /// <summary>One graded attempt (only sections whose grades are published count).</summary>
        private sealed record Attempt(int EnrollmentId, int SemesterId, string SemesterName, DateOnly SemesterStart, Term Term,
            int CourseId, string CourseCode, string CourseTitle, int CreditHours, LetterGrade Letter, decimal Points, bool IsRetake,
            bool IsPassFail);

        private sealed record Transfer(int Id, int CourseId, string CourseCode, string CourseTitle, int CreditHours, string Institution,
            string OriginalCourse, decimal Mark, LetterGrade Letter, string Reason, DateTimeOffset ApprovedAt, string? ApprovedBy,
            bool FromSemesterSystem);

        private async Task<List<Attempt>> LoadAttemptsAsync(int studentId, CancellationToken ct)
        {
            var rows = await db.Enrollments.AsNoTracking()
                .Where(e => e.StudentId == studentId && e.Letter != null &&
                            (e.Status == EnrollmentStatus.Completed || e.Status == EnrollmentStatus.Withdrawn))
                .Select(e => new
                {
                    e.Id,
                    e.Section!.SemesterId,
                    SemesterName = e.Section.Semester!.Name,
                    e.Section.Semester.StartDate,
                    e.Section.Semester.Term,
                    e.Section.CourseId,
                    e.Section.Course!.Code,
                    e.Section.Course.Title,
                    e.Section.Course.CreditHours,
                    e.Section.Course.IsPassFail,
                    e.Letter,
                    e.GradePoints,
                    e.IsRetake
                })
                .ToListAsync(ct);

            return rows.Select(r => new Attempt(r.Id, r.SemesterId, r.SemesterName, r.StartDate, r.Term, r.CourseId, r.Code, r.Title,
                    r.CreditHours, r.Letter!.Value, r.GradePoints ?? 0m, r.IsRetake, r.IsPassFail))
                .OrderBy(a => a.SemesterStart).ThenBy(a => a.CourseCode).ToList();
        }

        private async Task<List<Transfer>> LoadTransfersAsync(int studentId, CancellationToken ct) =>
            (await db.TransferCredits.AsNoTracking().Where(t => t.StudentId == studentId)
                .Select(t => new { t.Id, t.CourseId, t.Course!.Code, t.Course.Title, t.Course.CreditHours, t.Institution, t.OriginalCourse,
                    t.Mark, t.Letter, t.Reason, t.ApprovedAt, t.ApprovedBy, t.FromSemesterSystem })
                .ToListAsync(ct))
            .Select(t => new Transfer(t.Id, t.CourseId, t.Code, t.Title, t.CreditHours, t.Institution, t.OriginalCourse, t.Mark, t.Letter,
                t.Reason, t.ApprovedAt, t.ApprovedBy, t.FromSemesterSystem))
            .OrderBy(t => t.CourseCode).ToList();

        internal static TransferCreditDto ToDto(int id, int courseId, string code, string title, int hours, string institution,
            string originalCourse, decimal mark, LetterGrade letter, string reason, DateTimeOffset approvedAt, string? approvedBy,
            bool fromSemesterSystem = false) =>
            new(id, courseId, code, title, hours, institution, originalCourse, mark, GradingPolicy.Display(letter), reason, approvedAt, approvedBy,
                fromSemesterSystem);

        /// <summary>
        /// Best attempt of each course among the given attempts (highest points, then a pass, then the latest).
        /// W and I are left out; P and NP (pass/fail courses) are kept but never count in the GPA.
        /// </summary>
        private static Dictionary<int, Attempt> BestAttempts(IEnumerable<Attempt> attempts) =>
            attempts.Where(a => a.Letter is not (LetterGrade.W or LetterGrade.I))
                .GroupBy(a => a.CourseId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.Points)
                    .ThenByDescending(a => GradingPolicy.IsPassing(a.Letter))
                    .ThenByDescending(a => a.SemesterStart).First());

        private static decimal GpaOf(Dictionary<int, Attempt> best) =>
            GpaCalculator.Weighted(best.Values.Where(a => GradingPolicy.CountsInGpa(a.Letter)).Select(a => (a.Points, a.CreditHours)));

        /// <summary>
        /// Courses whose pass is held (bylaw art. 16): taken under a prerequisite waiver while the prerequisite is not passed yet.
        /// </summary>
        private static HashSet<int> HeldCourses(Dictionary<int, Attempt> best, IEnumerable<(int CourseId, int RequiredCourseId)> waivers,
            IEnumerable<Transfer> transfers)
        {
            var transferred = transfers.Select(t => t.CourseId).ToHashSet();
            return waivers.Where(w => !transferred.Contains(w.RequiredCourseId) &&
                                      !(best.TryGetValue(w.RequiredCourseId, out var required) && GradingPolicy.IsPassing(required.Letter)))
                .Select(w => w.CourseId).ToHashSet();
        }

        /// <summary>Hours passed: best passing attempts (not held, not pass/fail) plus transferred courses not also passed here.</summary>
        private static int EarnedHours(Dictionary<int, Attempt> best, HashSet<int> held, IEnumerable<Transfer> transfers)
        {
            var passed = best.Values.Where(a => GradingPolicy.IsPassing(a.Letter) && !held.Contains(a.CourseId) && !a.IsPassFail).ToList();
            var passedIds = passed.Select(a => a.CourseId).ToHashSet();
            return passed.Sum(a => a.CreditHours) + transfers.Where(t => !passedIds.Contains(t.CourseId)).Sum(t => t.CreditHours);
        }

        private async Task<List<(int CourseId, int RequiredCourseId)>> LoadWaiversAsync(int studentId, CancellationToken ct) =>
            (await db.PrerequisiteWaivers.AsNoTracking().Where(w => w.StudentId == studentId)
                .Select(w => new { w.CourseId, w.RequiredCourseId }).ToListAsync(ct))
            .Select(w => (w.CourseId, w.RequiredCourseId)).ToList();

        /// <summary>
        /// Regular (Fall and Spring) semesters from the student's admission until the given day, not counting the semesters
        /// the board suspended (bylaw art. 20).
        /// </summary>
        internal static async Task<int> RegularSemestersElapsedAsync(AppDbContext db, int studentId, int admissionYear, DateOnly until,
            bool countSuspended, CancellationToken ct)
        {
            var from = StudyPeriodPolicy.AdmissionStart(admissionYear);
            var suspended = countSuspended
                ? new List<int>()
                : await db.StudentSuspensions.Where(x => x.StudentId == studentId).Select(x => x.SemesterId).ToListAsync(ct);
            return await db.Semesters.CountAsync(s => s.Term != Term.Summer && s.StartDate >= from && s.StartDate <= until &&
                                                      !suspended.Contains(s.Id), ct);
        }

        public async Task RecalculateAsync(int studentId, CancellationToken ct = default)
        {
            var student = await db.Students.Include(s => s.Program).FirstAsync(s => s.Id == studentId, ct);
            var program = student.Program!;
            var attempts = await LoadAttemptsAsync(studentId, ct);
            var transfers = await LoadTransfersAsync(studentId, ct);
            var waivers = await LoadWaiversAsync(studentId, ct);
            var notRegistered = await db.NonRegistrationWarnings.AsNoTracking().Where(w => w.StudentId == studentId)
                .Select(w => new { w.SemesterId, w.Semester!.Name, w.Semester.StartDate, w.Semester.Term })
                .ToListAsync(ct);
            var existing = await db.SemesterRecords.Where(r => r.StudentId == studentId).ToListAsync(ct);
            var chanceStart = student.FinalChanceFromSemesterId is int chanceId
                ? await db.Semesters.Where(s => s.Id == chanceId).Select(s => (DateOnly?)s.StartDate).FirstOrDefaultAsync(ct)
                : null;

            var standing = AcademicStanding.Good;
            var warnings = new AcademicStandingPolicy.WarningState(0, 0);
            var cumulativeGpa = 0m;
            var earned = EarnedHours(new(), new(), transfers);
            var regularSemesters = 0;
            var regularSemestersInChance = 0;
            var chanceExpired = false;

            // The timeline: semesters with graded courses, and regular semesters the student didn't register for (art. 11).
            var timeline = attempts.GroupBy(a => (a.SemesterId, a.SemesterStart, a.Term))
                .Select(g => (g.Key.SemesterId, g.Key.SemesterStart, g.Key.Term, Attempts: g.ToList()))
                .Concat(notRegistered.Where(n => attempts.All(a => a.SemesterId != n.SemesterId))
                    .Select(n => (n.SemesterId, SemesterStart: n.StartDate, n.Term, Attempts: new List<Attempt>())))
                .OrderBy(s => s.SemesterStart).ToList();
            var seen = new List<Attempt>();
            int? academicYear = null;
            var level = LevelPolicy.For(earned);

            foreach (var semester in timeline)
            {
                var term = semester.Term;
                // Art. 28: the level is set at the start of each academic year from the hours passed by then.
                var year = LevelPolicy.AcademicYearOf(semester.SemesterStart);
                if (year != academicYear)
                {
                    academicYear = year;
                    level = LevelPolicy.For(earned);
                }
                var skipped = semester.Attempts.Count == 0;
                var graded = semester.Attempts.Where(a => GradingPolicy.CountsInGpa(a.Letter)).ToList();
                var semesterGpa = GpaCalculator.Weighted(graded.Select(a => (a.Points, a.CreditHours)));

                seen.AddRange(semester.Attempts);
                var best = BestAttempts(seen);
                cumulativeGpa = GpaOf(best);
                var held = HeldCourses(best, waivers, transfers);
                earned = EarnedHours(best, held, transfers);

                var gradedHours = graded.Sum(a => a.CreditHours);
                var warned = false;
                if (!student.IsAuditor && standing != AcademicStanding.Dismissed && (gradedHours > 0 || skipped))
                {
                    // Not registering gives a warning whatever the GPA; otherwise the cumulative GPA decides.
                    warned = skipped || AcademicStandingPolicy.IsWarning(cumulativeGpa, firstSemester: regularSemesters == 0, term, options.ProbationGpa);
                    warnings = AcademicStandingPolicy.Next(warnings, warned, term);
                    if (term != Term.Summer)
                        standing = AcademicStandingPolicy.Standing(warnings, warned, level);
                }
                if (term != Term.Summer && gradedHours > 0)
                    regularSemesters++;

                // The board's final chance: two more regular semesters and a summer to meet the graduation requirements.
                if (chanceStart != null && semester.SemesterStart >= chanceStart)
                {
                    var graduates = earned >= program.RequiredCreditHours && cumulativeGpa >= program.MinimumGraduationGpa;
                    var chanceUsedUp = regularSemestersInChance >= 2; // this semester comes after the two regular ones
                    if (term != Term.Summer)
                        regularSemestersInChance++;
                    chanceExpired = !graduates && chanceUsedUp;
                    standing = graduates ? AcademicStanding.Good
                        : chanceExpired ? AcademicStanding.Dismissed
                        : AcademicStanding.FinalWarning;
                }

                var record = existing.FirstOrDefault(r => r.SemesterId == semester.SemesterId);
                if (record == null)
                {
                    record = new StudentSemesterRecord { StudentId = studentId, SemesterId = semester.SemesterId };
                    db.SemesterRecords.Add(record);
                }
                else
                {
                    existing.Remove(record);
                }

                record.SemesterGpa = semesterGpa;
                record.AttemptedHours = gradedHours;
                record.EarnedHours = semester.Attempts
                    .Where(a => GradingPolicy.IsPassing(a.Letter) && !held.Contains(a.CourseId) && !a.IsPassFail).Sum(a => a.CreditHours);
                record.CumulativeGpa = cumulativeGpa;
                record.Standing = standing;
                record.Level = level;
                record.Warned = warned;
                record.NotRegistered = skipped;
            }

            db.SemesterRecords.RemoveRange(existing);

            // A final chance granted for semesters not graded yet: the student studies on a final warning.
            var chanceOpen = chanceStart != null && !chanceExpired;
            if (chanceOpen && standing == AcademicStanding.Dismissed)
                standing = AcademicStanding.FinalWarning;

            // Art. 20: dismissed after 20 regular semesters (suspensions not counted) without meeting the graduation requirements.
            var graduationMet = earned >= program.RequiredCreditHours && cumulativeGpa >= program.MinimumGraduationGpa;
            var elapsed = await RegularSemestersElapsedAsync(db, studentId, student.AdmissionYear, options.Today(clock), countSuspended: false, ct);
            var periodExceeded = !student.IsAuditor && !graduationMet && elapsed > StudyPeriodPolicy.MaximumRegularSemesters;
            if (periodExceeded)
                standing = chanceOpen ? AcademicStanding.FinalWarning : AcademicStanding.Dismissed;

            if (student.IsAuditor)
            {
                standing = AcademicStanding.Good;
                warnings = new(0, 0);
            }

            var previousStanding = student.Standing;
            student.Level = academicYear == LevelPolicy.AcademicYearOf(options.Today(clock)) ? level : LevelPolicy.For(earned);
            student.CumulativeGpa = cumulativeGpa;
            student.EarnedCreditHours = earned;
            student.Standing = standing;
            student.WarningCount = warnings.Total;

            if (standing != previousStanding)
            {
                if (standing == AcademicStanding.Dismissed && student.Status == StudentStatus.Active)
                    student.Status = StudentStatus.Dismissed;

                var finalChance = AcademicStandingPolicy.EligibleForFinalChance(earned, program.RequiredCreditHours) && student.FinalChanceFromSemesterId == null
                    ? " You have passed at least 80% of the hours needed to graduate, so the institute's board can give you a final chance of two more semesters and a summer."
                    : "";
                await notifications.NotifyStudentAsync(studentId, "Academic standing changed", standing switch
                {
                    AcademicStanding.Probation => $"Your cumulative GPA ({cumulativeGpa:0.00}) is below {options.ProbationGpa:0.00}, or you didn't register for a semester. You have received academic warning number {warnings.Total}.",
                    AcademicStanding.FinalWarning => $"You have received academic warning number {warnings.Total}. This is a final warning: one more warning leads to dismissal.",
                    AcademicStanding.Dismissed when periodExceeded =>
                        $"You have been dismissed: you have studied {elapsed} regular semesters, more than the maximum of {StudyPeriodPolicy.MaximumRegularSemesters}, without meeting the graduation requirements. Please contact the registrar." + finalChance,
                    AcademicStanding.Dismissed => "You have been academically dismissed. Please contact the registrar." + finalChance,
                    _ => "You are in good academic standing."
                }, ct);
            }
        }

        public async Task<Result<TranscriptDto>> GetTranscriptAsync(int studentId, CancellationToken ct = default)
        {
            var student = await db.Students.AsNoTracking()
                .Select(s => new { s.Id, s.StudentNumber, s.FullName, ProgramName = s.Program!.Name, s.CumulativeGpa, s.EarnedCreditHours, s.Standing })
                .FirstOrDefaultAsync(s => s.Id == studentId, ct);
            if (student == null)
                return Result<TranscriptDto>.NotFound("Student not found.");

            var attempts = await LoadAttemptsAsync(studentId, ct);
            var counted = BestAttempts(attempts).Values.Where(a => GradingPolicy.CountsInGpa(a.Letter)).Select(a => a.EnrollmentId).ToHashSet();
            var records = await db.SemesterRecords.AsNoTracking().Where(r => r.StudentId == studentId)
                .Select(r => new { Record = r, r.Semester!.Name, r.Semester.StartDate })
                .ToListAsync(ct);

            var byId = records.ToDictionary(r => r.Record.SemesterId);
            var semesterIds = attempts.Select(a => (a.SemesterId, a.SemesterName, a.SemesterStart))
                .Concat(records.Where(r => r.Record.NotRegistered).Select(r => (r.Record.SemesterId, SemesterName: r.Name, SemesterStart: r.StartDate)))
                .Distinct().OrderBy(s => s.SemesterStart).ToList();

            var semesters = semesterIds.Select(s =>
            {
                byId.TryGetValue(s.SemesterId, out var row);
                var record = row?.Record;
                var courses = attempts.Where(a => a.SemesterId == s.SemesterId)
                    .Select(a => new TranscriptCourseDto(a.CourseCode, a.CourseTitle, a.CreditHours, GradingPolicy.Display(a.Letter),
                        GradingPolicy.CountsInGpa(a.Letter) ? a.Points : null, a.IsRetake, counted.Contains(a.EnrollmentId))).ToList();
                var cumulative = record?.CumulativeGpa ?? 0m;
                return new TranscriptSemesterDto(s.SemesterId, s.SemesterName, courses, record?.SemesterGpa ?? 0m, cumulative,
                    record?.EarnedHours ?? 0, record?.Standing ?? AcademicStanding.Good, RatingPolicy.Of(cumulative), record?.NotRegistered ?? false);
            }).ToList();

            var transfers = (await LoadTransfersAsync(studentId, ct))
                .Select(t => ToDto(t.Id, t.CourseId, t.CourseCode, t.CourseTitle, t.CreditHours, t.Institution, t.OriginalCourse, t.Mark,
                    t.Letter, t.Reason, t.ApprovedAt, t.ApprovedBy, t.FromSemesterSystem)).ToList();

            return Result<TranscriptDto>.Ok(new TranscriptDto(student.Id, student.StudentNumber, student.FullName, student.ProgramName,
                semesters, student.CumulativeGpa, student.EarnedCreditHours, student.Standing, RatingPolicy.Of(student.CumulativeGpa), transfers));
        }

        public async Task<Result<DegreeAuditDto>> GetDegreeAuditAsync(int studentId, CancellationToken ct = default)
        {
            var student = await db.Students.AsNoTracking().Include(s => s.Program)
                .FirstOrDefaultAsync(s => s.Id == studentId, ct);
            if (student == null)
                return Result<DegreeAuditDto>.NotFound("Student not found.");
            var program = student.Program!;

            var plan = await db.StudyPlanCourses.AsNoTracking().Where(p => p.ProgramId == program.Id)
                .Select(p => new { p.CourseId, p.Course!.Code, p.Course.Title, p.Course.CreditHours, p.Course.IsPassFail, p.Category, p.RecommendedLevel,
                    p.RecommendedSemester, p.RequirementGroupId, GroupName = p.RequirementGroup != null ? p.RequirementGroup.Name : null })
                .OrderBy(p => p.RecommendedLevel).ThenBy(p => p.RecommendedSemester ?? 3).ThenBy(p => p.Code)
                .ToListAsync(ct);

            var attempts = await LoadAttemptsAsync(studentId, ct);
            var transfers = await LoadTransfersAsync(studentId, ct);
            var best = BestAttempts(attempts);
            var held = HeldCourses(best, await LoadWaiversAsync(studentId, ct), transfers);
            var transferred = transfers.ToDictionary(t => t.CourseId);
            var inProgress = await db.Enrollments.AsNoTracking()
                .Where(e => e.StudentId == studentId && (e.Status == EnrollmentStatus.Registered || e.Status == EnrollmentStatus.PendingApproval))
                .Select(e => e.Section!.CourseId).ToListAsync(ct);

            AuditCourseDto Describe(int courseId, string code, string title, int hours, CourseCategory category, int level, int? semester, string? group)
            {
                best.TryGetValue(courseId, out var attempt);
                var passedHere = attempt != null && GradingPolicy.IsPassing(attempt.Letter);
                var status = passedHere && held.Contains(courseId) ? "PendingPrerequisite"
                    : passedHere ? "Passed"
                    : transferred.ContainsKey(courseId) ? "Transferred"
                    : inProgress.Contains(courseId) ? "InProgress"
                    : attempt != null ? "Failed"
                    : "NotTaken";
                var letter = status == "Transferred" ? GradingPolicy.Display(transferred[courseId].Letter)
                    : attempt == null ? null : GradingPolicy.Display(attempt.Letter);
                return new AuditCourseDto(code, title, hours, category, level, status, letter, semester, group);
            }

            static bool Done(AuditCourseDto c) => c.Status is "Passed" or "Transferred";

            var mandatory = plan.Where(p => p.Category == CourseCategory.Mandatory)
                .Select(p => Describe(p.CourseId, p.Code, p.Title, p.CreditHours, p.Category, p.RecommendedLevel, p.RecommendedSemester, p.GroupName)).ToList();
            var electives = plan.Where(p => p.Category == CourseCategory.Elective)
                .Select(p => Describe(p.CourseId, p.Code, p.Title, p.CreditHours, p.Category, p.RecommendedLevel, p.RecommendedSemester, p.GroupName)).ToList();
            var passFailCodes = plan.Where(p => p.IsPassFail).Select(p => p.Code).ToHashSet();
            var electiveHours = electives.Where(c => Done(c) && !passFailCodes.Contains(c.CourseCode)).Sum(c => c.CreditHours);

            // The parts of the program's hours (e.g. humanities 12, math and basic sciences 21): hours passed in each.
            var doneCodes = mandatory.Concat(electives).Where(Done).Select(c => c.CourseCode).ToHashSet();
            var groups = (await db.RequirementGroups.AsNoTracking().Where(g => g.ProgramId == program.Id)
                    .OrderBy(g => g.SortOrder).ThenBy(g => g.Name).Select(g => new { g.Id, g.Name, g.RequiredHours }).ToListAsync(ct))
                .Select(g =>
                {
                    var earnedInGroup = plan.Where(p => p.RequirementGroupId == g.Id && !p.IsPassFail && doneCodes.Contains(p.Code)).Sum(p => p.CreditHours);
                    return new RequirementGroupAuditDto(g.Name, g.RequiredHours, earnedInGroup, earnedInGroup >= g.RequiredHours);
                }).ToList();

            var today = options.Today(clock);
            var studied = attempts.Where(a => a.Term != Term.Summer && a.Letter is not (LetterGrade.W or LetterGrade.I))
                .Select(a => a.SemesterId).Distinct().Count();
            var elapsed = await RegularSemestersElapsedAsync(db, studentId, student.AdmissionYear, today, countSuspended: false, ct);

            var outstanding = new List<string>();
            if (student.IsAuditor)
                outstanding.Add("Auditing students take courses without working toward a degree.");
            var missing = mandatory.Where(c => !Done(c)).Select(c => c.CourseCode).ToList();
            if (missing.Count > 0)
                outstanding.Add($"Mandatory courses not passed yet: {string.Join(", ", missing)}.");
            if (electiveHours < program.RequiredElectiveHours)
                outstanding.Add($"Elective hours: {electiveHours} of {program.RequiredElectiveHours}.");
            foreach (var group in groups.Where(g => !g.Completed))
                outstanding.Add($"{group.Name}: {group.EarnedHours} of {group.RequiredHours} hours.");
            if (student.EarnedCreditHours < program.RequiredCreditHours)
                outstanding.Add($"Credit hours: {student.EarnedCreditHours} of {program.RequiredCreditHours}.");
            if (student.CumulativeGpa < program.MinimumGraduationGpa)
                outstanding.Add($"Cumulative GPA {student.CumulativeGpa:0.00} is below the required {program.MinimumGraduationGpa:0.00}.");
            if (studied < StudyPeriodPolicy.MinimumRegularSemesters)
                outstanding.Add($"Regular semesters of study: {studied} of at least {StudyPeriodPolicy.MinimumRegularSemesters}.");

            var eligible = outstanding.Count == 0;
            var (honours, notes) = await HonoursAsync(studentId, student.AdmissionYear, attempts, eligible, ct);
            if (student.FailedAtPreviousInstitution)
            {
                notes.Add("Failed or was barred from a course at the college they transferred from.");
                honours = false;
            }

            return Result<DegreeAuditDto>.Ok(new DegreeAuditDto(student.Id, program.Name, program.RequiredCreditHours, student.EarnedCreditHours,
                program.RequiredElectiveHours, electiveHours, student.CumulativeGpa, program.MinimumGraduationGpa,
                mandatory, electives, eligible, outstanding,
                studied, StudyPeriodPolicy.MinimumRegularSemesters, elapsed, StudyPeriodPolicy.MaximumRegularSemesters,
                RatingPolicy.Of(student.CumulativeGpa), honours, notes, groups));
        }

        /// <summary>
        /// Bylaw art. 12: honours for a student who passed the courses of every level with "Very good" or above (a GPA of
        /// 3.0 in each level), within 4 years, and never failed a course or was barred from an exam.
        /// </summary>
        private async Task<(bool Eligible, List<string> Notes)> HonoursAsync(int studentId, int admissionYear, List<Attempt> attempts,
            bool graduates, CancellationToken ct)
        {
            var notes = new List<string>();
            if (!graduates)
                notes.Add("Honours are decided when the graduation requirements are met.");

            var levels = await db.SemesterRecords.AsNoTracking().Where(r => r.StudentId == studentId)
                .ToDictionaryAsync(r => r.SemesterId, r => r.Level, ct);
            foreach (var level in attempts.Where(a => GradingPolicy.CountsInGpa(a.Letter))
                         .GroupBy(a => levels.TryGetValue(a.SemesterId, out var l) ? l : 1).OrderBy(g => g.Key))
            {
                var gpa = GpaCalculator.Weighted(level.Select(a => (a.Points, a.CreditHours)));
                if (gpa < HonoursPolicy.MinimumLevelGpa)
                    notes.Add($"Level {level.Key}: GPA {gpa:0.00}, below {HonoursPolicy.MinimumLevelGpa:0.0} (Very good).");
            }

            if (attempts.Any(a => GradingPolicy.IsFailing(a.Letter)))
                notes.Add("Failed a course.");
            if (await db.Enrollments.AnyAsync(e => e.StudentId == studentId && e.ExamBarred, ct))
                notes.Add("Was barred from a final exam.");

            var last = attempts.Where(a => a.Term != Term.Summer).Select(a => a.SemesterStart).DefaultIfEmpty(options.Today(clock)).Max();
            var span = await RegularSemestersElapsedAsync(db, studentId, admissionYear, last, countSuspended: true, ct);
            if (span > StudyPeriodPolicy.HonoursRegularSemesters)
                notes.Add($"Studied {span} regular semesters, more than 4 years.");

            return (notes.Count == 0, notes);
        }
    }
}
