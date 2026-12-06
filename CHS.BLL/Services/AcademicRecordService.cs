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
        private readonly AcademicOptions options;

        public AcademicRecordService(AppDbContext db, INotificationService notifications, IOptions<AcademicOptions> options)
        {
            this.db = db;
            this.notifications = notifications;
            this.options = options.Value;
        }

        /// <summary>One graded attempt (only sections whose grades are published count).</summary>
        private sealed record Attempt(int EnrollmentId, int SemesterId, string SemesterName, DateOnly SemesterStart, Term Term,
            int CourseId, string CourseCode, string CourseTitle, int CreditHours, LetterGrade Letter, decimal Points, bool IsRetake);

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
                    e.Letter,
                    e.GradePoints,
                    e.IsRetake
                })
                .ToListAsync(ct);

            return rows.Select(r => new Attempt(r.Id, r.SemesterId, r.SemesterName, r.StartDate, r.Term, r.CourseId, r.Code, r.Title,
                    r.CreditHours, r.Letter!.Value, r.GradePoints ?? 0m, r.IsRetake))
                .OrderBy(a => a.SemesterStart).ThenBy(a => a.CourseCode).ToList();
        }

        /// <summary>Best attempt of each course among the given attempts (highest points; latest wins a tie).</summary>
        private static Dictionary<int, Attempt> BestAttempts(IEnumerable<Attempt> attempts) =>
            attempts.Where(a => GradingPolicy.CountsInGpa(a.Letter))
                .GroupBy(a => a.CourseId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.Points).ThenByDescending(a => a.SemesterStart).First());

        /// <summary>
        /// Courses whose pass is held (bylaw art. 16): taken under a prerequisite waiver while the prerequisite is not passed yet.
        /// </summary>
        private static HashSet<int> HeldCourses(Dictionary<int, Attempt> best, IEnumerable<(int CourseId, int RequiredCourseId)> waivers) =>
            waivers.Where(w => !(best.TryGetValue(w.RequiredCourseId, out var required) && GradingPolicy.IsPassing(required.Letter)))
                .Select(w => w.CourseId).ToHashSet();

        private static int EarnedHours(Dictionary<int, Attempt> best, HashSet<int> held) =>
            best.Values.Where(a => GradingPolicy.IsPassing(a.Letter) && !held.Contains(a.CourseId)).Sum(a => a.CreditHours);

        private async Task<List<(int CourseId, int RequiredCourseId)>> LoadWaiversAsync(int studentId, CancellationToken ct) =>
            (await db.PrerequisiteWaivers.AsNoTracking().Where(w => w.StudentId == studentId)
                .Select(w => new { w.CourseId, w.RequiredCourseId }).ToListAsync(ct))
            .Select(w => (w.CourseId, w.RequiredCourseId)).ToList();

        public async Task RecalculateAsync(int studentId, CancellationToken ct = default)
        {
            var student = await db.Students.Include(s => s.Program).FirstAsync(s => s.Id == studentId, ct);
            var program = student.Program!;
            var attempts = await LoadAttemptsAsync(studentId, ct);
            var waivers = await LoadWaiversAsync(studentId, ct);
            var existing = await db.SemesterRecords.Where(r => r.StudentId == studentId).ToListAsync(ct);
            var chanceStart = student.FinalChanceFromSemesterId is int chanceId
                ? await db.Semesters.Where(s => s.Id == chanceId).Select(s => (DateOnly?)s.StartDate).FirstOrDefaultAsync(ct)
                : null;

            var standing = AcademicStanding.Good;
            var warnings = new AcademicStandingPolicy.WarningState(0, 0);
            var cumulativeGpa = 0m;
            var earned = 0;
            var regularSemesters = 0;
            var regularSemestersInChance = 0;
            var chanceExpired = false;
            var semesters = attempts.GroupBy(a => (a.SemesterId, a.SemesterStart, a.Term)).OrderBy(g => g.Key.SemesterStart).ToList();

            for (var i = 0; i < semesters.Count; i++)
            {
                var semester = semesters[i];
                var term = semester.Key.Term;
                var level = LevelPolicy.For(earned); // level at the start of the semester
                var graded = semester.Where(a => GradingPolicy.CountsInGpa(a.Letter)).ToList();
                var semesterGpa = GpaCalculator.Weighted(graded.Select(a => (a.Points, a.CreditHours)));

                var best = BestAttempts(semesters.Take(i + 1).SelectMany(g => g));
                cumulativeGpa = GpaCalculator.Weighted(best.Values.Select(a => (a.Points, a.CreditHours)));
                var held = HeldCourses(best, waivers);
                earned = EarnedHours(best, held);

                var gradedHours = graded.Sum(a => a.CreditHours);
                var warned = false;
                if (gradedHours > 0 && standing != AcademicStanding.Dismissed)
                {
                    warned = AcademicStandingPolicy.IsWarning(cumulativeGpa, firstSemester: regularSemesters == 0, term, options.ProbationGpa);
                    warnings = AcademicStandingPolicy.Next(warnings, warned, term);
                    if (term != Term.Summer)
                        standing = AcademicStandingPolicy.Standing(warnings, warned, level);
                }
                if (term != Term.Summer && gradedHours > 0)
                    regularSemesters++;

                // The board's final chance: two more regular semesters and a summer to meet the graduation requirements.
                if (chanceStart != null && semester.Key.SemesterStart >= chanceStart)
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

                var record = existing.FirstOrDefault(r => r.SemesterId == semester.Key.SemesterId);
                if (record == null)
                {
                    record = new StudentSemesterRecord { StudentId = studentId, SemesterId = semester.Key.SemesterId };
                    db.SemesterRecords.Add(record);
                }
                else
                {
                    existing.Remove(record);
                }

                record.SemesterGpa = semesterGpa;
                record.AttemptedHours = gradedHours;
                record.EarnedHours = graded.Where(a => GradingPolicy.IsPassing(a.Letter) && !held.Contains(a.CourseId)).Sum(a => a.CreditHours);
                record.CumulativeGpa = cumulativeGpa;
                record.Standing = standing;
                record.Level = level;
                record.Warned = warned;
            }

            db.SemesterRecords.RemoveRange(existing);

            // A final chance granted for semesters not graded yet: the student studies on a final warning.
            if (chanceStart != null && !chanceExpired && standing == AcademicStanding.Dismissed)
                standing = AcademicStanding.FinalWarning;

            var previousStanding = student.Standing;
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
                    AcademicStanding.Probation => $"Your cumulative GPA ({cumulativeGpa:0.00}) is below {options.ProbationGpa:0.00}. You have received academic warning number {warnings.Total}.",
                    AcademicStanding.FinalWarning => $"Your cumulative GPA ({cumulativeGpa:0.00}) is below {options.ProbationGpa:0.00}. This is a final warning: one more warning leads to dismissal.",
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
            var counted = BestAttempts(attempts).Values.Select(a => a.EnrollmentId).ToHashSet();
            var records = await db.SemesterRecords.AsNoTracking().Where(r => r.StudentId == studentId).ToDictionaryAsync(r => r.SemesterId, ct);

            var semesters = attempts.GroupBy(a => (a.SemesterId, a.SemesterName, a.SemesterStart)).OrderBy(g => g.Key.SemesterStart)
                .Select(g =>
                {
                    records.TryGetValue(g.Key.SemesterId, out var record);
                    return new TranscriptSemesterDto(g.Key.SemesterId, g.Key.SemesterName,
                        g.Select(a => new TranscriptCourseDto(a.CourseCode, a.CourseTitle, a.CreditHours, GradingPolicy.Display(a.Letter),
                            GradingPolicy.CountsInGpa(a.Letter) ? a.Points : null, a.IsRetake, counted.Contains(a.EnrollmentId))).ToList(),
                        record?.SemesterGpa ?? 0m, record?.CumulativeGpa ?? 0m, record?.EarnedHours ?? 0, record?.Standing ?? AcademicStanding.Good);
                }).ToList();

            return Result<TranscriptDto>.Ok(new TranscriptDto(student.Id, student.StudentNumber, student.FullName, student.ProgramName,
                semesters, student.CumulativeGpa, student.EarnedCreditHours, student.Standing));
        }

        public async Task<Result<DegreeAuditDto>> GetDegreeAuditAsync(int studentId, CancellationToken ct = default)
        {
            var student = await db.Students.AsNoTracking().Include(s => s.Program)
                .FirstOrDefaultAsync(s => s.Id == studentId, ct);
            if (student == null)
                return Result<DegreeAuditDto>.NotFound("Student not found.");
            var program = student.Program!;

            var plan = await db.StudyPlanCourses.AsNoTracking().Where(p => p.ProgramId == program.Id)
                .Select(p => new { p.CourseId, p.Course!.Code, p.Course.Title, p.Course.CreditHours, p.Category, p.RecommendedLevel })
                .OrderBy(p => p.RecommendedLevel).ThenBy(p => p.Code)
                .ToListAsync(ct);

            var attempts = await LoadAttemptsAsync(studentId, ct);
            var best = BestAttempts(attempts);
            var held = HeldCourses(best, await LoadWaiversAsync(studentId, ct));
            var inProgress = await db.Enrollments.AsNoTracking()
                .Where(e => e.StudentId == studentId && (e.Status == EnrollmentStatus.Registered || e.Status == EnrollmentStatus.PendingApproval))
                .Select(e => e.Section!.CourseId).ToListAsync(ct);

            AuditCourseDto Describe(int courseId, string code, string title, int hours, CourseCategory category, int level)
            {
                best.TryGetValue(courseId, out var attempt);
                var status = attempt != null && GradingPolicy.IsPassing(attempt.Letter) && held.Contains(courseId) ? "PendingPrerequisite"
                    : attempt != null && GradingPolicy.IsPassing(attempt.Letter) ? "Passed"
                    : inProgress.Contains(courseId) ? "InProgress"
                    : attempt != null ? "Failed"
                    : "NotTaken";
                return new AuditCourseDto(code, title, hours, category, level, status, attempt == null ? null : GradingPolicy.Display(attempt.Letter));
            }

            var mandatory = plan.Where(p => p.Category == CourseCategory.Mandatory)
                .Select(p => Describe(p.CourseId, p.Code, p.Title, p.CreditHours, p.Category, p.RecommendedLevel)).ToList();
            var electives = plan.Where(p => p.Category == CourseCategory.Elective)
                .Select(p => Describe(p.CourseId, p.Code, p.Title, p.CreditHours, p.Category, p.RecommendedLevel)).ToList();
            var electiveHours = electives.Where(c => c.Status == "Passed").Sum(c => c.CreditHours);

            var outstanding = new List<string>();
            var missing = mandatory.Where(c => c.Status != "Passed").Select(c => c.CourseCode).ToList();
            if (missing.Count > 0)
                outstanding.Add($"Mandatory courses not passed yet: {string.Join(", ", missing)}.");
            if (electiveHours < program.RequiredElectiveHours)
                outstanding.Add($"Elective hours: {electiveHours} of {program.RequiredElectiveHours}.");
            if (student.EarnedCreditHours < program.RequiredCreditHours)
                outstanding.Add($"Credit hours: {student.EarnedCreditHours} of {program.RequiredCreditHours}.");
            if (student.CumulativeGpa < program.MinimumGraduationGpa)
                outstanding.Add($"Cumulative GPA {student.CumulativeGpa:0.00} is below the required {program.MinimumGraduationGpa:0.00}.");

            return Result<DegreeAuditDto>.Ok(new DegreeAuditDto(student.Id, program.Name, program.RequiredCreditHours, student.EarnedCreditHours,
                program.RequiredElectiveHours, electiveHours, student.CumulativeGpa, program.MinimumGraduationGpa,
                mandatory, electives, outstanding.Count == 0, outstanding));
        }
    }
}
