using CHS.DAL.Entities;

namespace CHS.BLL.Policies
{
    public static class GradingPolicy
    {
        // Bylaw art. 27: 100 marks, 60 for the final and 40 for coursework.
        public const decimal MaxMidterm = 20m;
        public const decimal MaxFinal = 60m;
        public const decimal MaxPracticalExam = 10m;

        /// <summary>Continuous assessment: 20 in a theory course, 10 in a course with a practical exam.</summary>
        public static decimal MaxCoursework(bool hasPracticalExam) => hasPracticalExam ? 10m : 20m;

        // Bylaw art. 12. Points for each letter; the lowest pass is D (60%).
        private static readonly (decimal MinTotal, LetterGrade Letter, decimal Points)[] Scale =
        {
            (97m, LetterGrade.APlus, 4.0m),
            (93m, LetterGrade.A, 4.0m),
            (89m, LetterGrade.AMinus, 3.7m),
            (84m, LetterGrade.BPlus, 3.3m),
            (80m, LetterGrade.B, 3.0m),
            (76m, LetterGrade.BMinus, 2.7m),
            (73m, LetterGrade.CPlus, 2.3m),
            (70m, LetterGrade.C, 2.0m),
            (67m, LetterGrade.CMinus, 1.7m),
            (64m, LetterGrade.DPlus, 1.3m),
            (60m, LetterGrade.D, 1.0m),
        };

        /// <summary>Letter and points for a total out of 100. A student barred from the final gets F.</summary>
        public static (LetterGrade Letter, decimal Points) Calculate(decimal total, bool examBarred = false)
        {
            if (examBarred)
                return (LetterGrade.F, 0m);

            foreach (var (minTotal, letter, points) in Scale)
            {
                if (total >= minTotal)
                    return (letter, points);
            }
            return (LetterGrade.F, 0m);
        }

        // Bylaw art. 2, table 2: a course passed under the semester (annual) system converts with this scale; 50% passes.
        private static readonly (decimal MinTotal, LetterGrade Letter)[] SemesterSystemScale =
        {
            (95m, LetterGrade.APlus),
            (90m, LetterGrade.A),
            (85m, LetterGrade.AMinus),
            (80m, LetterGrade.BPlus),
            (75m, LetterGrade.B),
            (71m, LetterGrade.BMinus),
            (68m, LetterGrade.CPlus),
            (65m, LetterGrade.C),
            (60m, LetterGrade.CMinus),
            (55m, LetterGrade.DPlus),
            (50m, LetterGrade.D),
        };

        /// <summary>
        /// Letter for a transferred course: the credit-hours scale (art. 12), or table 2 of art. 2 when it was passed under
        /// the semester system. Transferred courses count toward the hours but not the GPA.
        /// </summary>
        public static LetterGrade TransferLetter(decimal mark, bool fromSemesterSystem)
        {
            if (!fromSemesterSystem)
                return Calculate(mark).Letter;
            foreach (var (minTotal, letter) in SemesterSystemScale)
            {
                if (mark >= minTotal)
                    return letter;
            }
            return LetterGrade.F;
        }

        /// <summary>Pass/fail course (art. 21): P from 60%, otherwise NP; a student barred from the final gets NP.</summary>
        public static LetterGrade PassFail(decimal total, bool examBarred = false) =>
            !examBarred && total >= PassMark ? LetterGrade.P : LetterGrade.NP;

        /// <summary>The lowest passing total (D, or P in a pass/fail course).</summary>
        public const decimal PassMark = 60m;

        /// <summary>Points of a letter on the scale (0 for F, W and I).</summary>
        public static decimal PointsOf(LetterGrade letter) =>
            Scale.Where(s => s.Letter == letter).Select(s => s.Points).FirstOrDefault();

        /// <summary>
        /// Applies a retake cap: a better letter is lowered to the cap (with the cap's points). F stays F.
        /// Letters are ordered best first, so a smaller enum value is a better grade.
        /// </summary>
        public static (LetterGrade Letter, decimal Points) ApplyCap((LetterGrade Letter, decimal Points) grade, LetterGrade? cap) =>
            cap is LetterGrade c && grade.Letter < c && grade.Letter <= LetterGrade.D ? (c, PointsOf(c)) : grade;

        /// <summary>True for letters that pass the course (D and above, or P).</summary>
        public static bool IsPassing(LetterGrade? letter) =>
            letter is not null and not LetterGrade.F and not LetterGrade.W and not LetterGrade.I and not LetterGrade.NP;

        /// <summary>True for a failing letter (F, or NP in a pass/fail course).</summary>
        public static bool IsFailing(LetterGrade? letter) => letter is LetterGrade.F or LetterGrade.NP;

        /// <summary>True for letters that count in the GPA (everything except W, I, P and NP).</summary>
        public static bool CountsInGpa(LetterGrade? letter) =>
            letter is not null and not LetterGrade.W and not LetterGrade.I and not LetterGrade.P and not LetterGrade.NP;

        public static string Display(LetterGrade? letter) => letter switch
        {
            null => "",
            LetterGrade.APlus => "A+",
            LetterGrade.AMinus => "A-",
            LetterGrade.BPlus => "B+",
            LetterGrade.BMinus => "B-",
            LetterGrade.CPlus => "C+",
            LetterGrade.CMinus => "C-",
            LetterGrade.DPlus => "D+",
            LetterGrade.DMinus => "D-",
            _ => letter.Value.ToString()
        };
    }

    /// <summary>Bylaw art. 13: credit-hour limits per semester.</summary>
    public static class CreditHourPolicy
    {
        /// <summary>Hours allowed in a new student's first regular semester, before any GPA exists.</summary>
        public const int FirstSemesterMaximumHours = 18;

        /// <summary>Hours allowed in the semester a student can graduate in.</summary>
        public const int GraduatingMaximumHours = 21;

        /// <summary>Fewest hours a student may hold in a regular semester (withdrawals can't go below it).</summary>
        public const int MinimumHours = 9;

        /// <summary>
        /// The fewest hours this student must hold this semester: 9 in a regular semester, none in summer, only the
        /// hours left when the student is about to graduate, none when the board made an exception.
        /// </summary>
        public static int MinimumHoursFor(Term term, int requiredHours, int earnedHours, bool boardException) =>
            term == Term.Summer || boardException ? 0 : Math.Max(0, Math.Min(MinimumHours, requiredHours - earnedHours));

        /// <summary>
        /// Maximum credit hours for a semester from the cumulative GPA (null = no GPA yet).
        /// Regular: GPA ≥ 3 → 21, 2 ≤ GPA &lt; 3 → 18, 1 ≤ GPA &lt; 2 → 15, GPA &lt; 1 → 12; first semester 18;
        /// 21 when the student can graduate this semester. Summer: GPA ≥ 3 → 9, otherwise 6.
        /// </summary>
        public static int MaximumHours(decimal? cumulativeGpa, Term term, bool graduating = false)
        {
            if (term == Term.Summer)
                return cumulativeGpa >= 3m ? 9 : 6;

            if (graduating)
                return GraduatingMaximumHours;

            if (cumulativeGpa is null)
                return FirstSemesterMaximumHours;

            return cumulativeGpa.Value switch
            {
                >= 3m => 21,
                >= 2m => 18,
                >= 1m => 15,
                _ => 12
            };
        }

        /// <summary>A student who still needs at most 21 hours can finish this semester.</summary>
        public static bool IsGraduating(int requiredHours, int earnedHours) =>
            earnedHours < requiredHours && requiredHours - earnedHours <= GraduatingMaximumHours;
    }

    /// <summary>Bylaw art. 28: a student's level comes from the hours passed.</summary>
    public static class LevelPolicy
    {
        /// <summary>
        /// The academic year a day belongs to, named by the year its Fall semester starts: the year starts on 1 August
        /// (Spring and Summer 2027 belong to 2026). Levels are set at its start (art. 28).
        /// </summary>
        public static int AcademicYearOf(DateOnly day) => day.Month >= 8 ? day.Year : day.Year - 1;

        public static int For(int earnedHours) => earnedHours switch
        {
            >= 102 => 4,
            >= 66 => 3,
            >= 32 => 2,
            _ => 1
        };

        /// <summary>The level of a course: its study-plan level, or else the hundreds digit of its code (CYS 311 → 3).</summary>
        public static int OfCourse(string code, int? planLevel)
        {
            if (planLevel is > 0)
                return planLevel.Value;
            var digit = code.FirstOrDefault(char.IsDigit);
            return digit == default ? 1 : Math.Max(1, digit - '0');
        }
    }

    /// <summary>A weekly time block, used to detect timetable and room/instructor clashes.</summary>
    public readonly record struct TimeBlock(DayOfWeek Day, TimeOnly Start, TimeOnly End)
    {
        /// <summary>Same day and the time ranges overlap. Back-to-back blocks (10:00-12:00 and 12:00-14:00) do not overlap.</summary>
        public bool Overlaps(TimeBlock other) => Day == other.Day && Start < other.End && other.Start < End;

        public override string ToString() => $"{Day} {Start:HH\\:mm}-{End:HH\\:mm}";
    }

    /// <summary>
    /// Bylaw art. 20. A regular semester that ends with a cumulative GPA below 2 gives an academic warning, except the
    /// student's first semester. Summer semesters give none. The student is dismissed after 6 warnings in all, or after
    /// 4 warnings in a row while at level 1 (6 in a row at a higher level).
    /// </summary>
    public static class AcademicStandingPolicy
    {
        public const int MaximumWarnings = 6;
        public const int MaximumConsecutiveAtLevelOne = 4;
        public const int MaximumConsecutiveAboveLevelOne = 6;

        /// <summary>Share of the graduation hours that makes a student facing dismissal eligible for a final chance.</summary>
        public const decimal FinalChanceHoursShare = 0.8m;

        public readonly record struct WarningState(int Total, int Consecutive);

        public static bool IsWarning(decimal cumulativeGpa, bool firstSemester, Term term, decimal warningGpa) =>
            term != Term.Summer && !firstSemester && cumulativeGpa < warningGpa;

        /// <summary>Counts after this semester: a warning adds one to both, a clear regular semester resets the run.</summary>
        public static WarningState Next(WarningState state, bool warned, Term term) =>
            term == Term.Summer ? state
            : warned ? new(state.Total + 1, state.Consecutive + 1)
            : state with { Consecutive = 0 };

        public static bool IsDismissed(WarningState state, int level) =>
            state.Total >= MaximumWarnings ||
            state.Consecutive >= (level <= 1 ? MaximumConsecutiveAtLevelOne : MaximumConsecutiveAboveLevelOne);

        /// <summary>Standing after a semester: Good, Probation (warned), Final warning (one more warning dismisses) or Dismissed.</summary>
        public static AcademicStanding Standing(WarningState state, bool warned, int level)
        {
            if (IsDismissed(state, level))
                return AcademicStanding.Dismissed;
            if (!warned)
                return AcademicStanding.Good;
            return IsDismissed(new(state.Total + 1, state.Consecutive + 1), level)
                ? AcademicStanding.FinalWarning
                : AcademicStanding.Probation;
        }

        public static bool EligibleForFinalChance(int earnedHours, int requiredHours) =>
            requiredHours > 0 && earnedHours >= requiredHours * FinalChanceHoursShare;
    }

    /// <summary>Bylaw art. 28: the overall rating from the cumulative GPA (each semester and at graduation).</summary>
    public static class RatingPolicy
    {
        public static string Of(decimal cumulativeGpa) => cumulativeGpa switch
        {
            >= 3.5m => "Excellent",
            >= 3m => "VeryGood",
            >= 2.5m => "Good",
            >= 2m => "Pass",
            >= 1m => "Weak",
            _ => "VeryWeak"
        };

        public static string Display(string rating) => rating switch
        {
            "VeryGood" => "Very good",
            "VeryWeak" => "Very weak",
            _ => rating
        };
    }

    /// <summary>Bylaw art. 8 and 20: how long a student may study.</summary>
    public static class StudyPeriodPolicy
    {
        /// <summary>Most regular (Fall and Spring) semesters, not counting approved suspensions: 10 years.</summary>
        public const int MaximumRegularSemesters = 20;

        /// <summary>Fewest regular semesters of study before graduating.</summary>
        public const int MinimumRegularSemesters = 7;

        /// <summary>Most regular semesters (4 years) for honours (art. 12).</summary>
        public const int HonoursRegularSemesters = 8;

        /// <summary>The first day counted for a student admitted in this year (the Fall semester starts the academic year).</summary>
        public static DateOnly AdmissionStart(int admissionYear) => new(admissionYear, 8, 1);
    }

    /// <summary>Bylaw art. 17: Incomplete (I) for a final exam missed with an accepted excuse.</summary>
    public static class IncompletePolicy
    {
        /// <summary>The excuse must reach the institute within 2 days of the exam.</summary>
        public const int ExcuseDays = 2;

        /// <summary>At least 60% of the coursework marks are needed for I; otherwise the course becomes W.</summary>
        public const decimal CourseworkShare = 0.6m;

        /// <summary>Most incompletes in one semester.</summary>
        public const int MaximumPerSemester = 2;

        /// <summary>The academic year a semester belongs to, by the year it starts in (Fall 2025, Spring 2026 → 2025).</summary>
        public static int AcademicYear(Term term, int year) => term == Term.Fall ? year : year - 1;

        /// <summary>The make-up final must be sat in the same or the next academic year: until 31 July two years on.</summary>
        public static DateOnly Deadline(Term term, int year) => new(AcademicYear(term, year) + 2, 7, 31);
    }

    /// <summary>Bylaw art. 2: no transfer for a student who has 75% or more of the graduation hours.</summary>
    public static class TransferPolicy
    {
        public const decimal MaximumHoursShare = 0.75m;

        public static bool Allowed(int hoursPassed, int requiredHours) => hoursPassed < requiredHours * MaximumHoursShare;

        /// <summary>Most changes of program while at the institute (art. 3).</summary>
        public const int MaximumProgramChanges = 2;
    }

    /// <summary>Bylaw arts. 15, 24 and 25: what a course and its prerequisites must look like.</summary>
    public static class CoursePolicy
    {
        /// <summary>Humanities and social sciences courses have 2 credit hours (art. 25).</summary>
        public const int HumanitiesHours = 2;

        /// <summary>Every other course has 3 credit hours: 2 hours of lectures and 2 of labs or exercises (art. 24).</summary>
        public const int StandardHours = 3;

        /// <summary>
        /// The problem with a course's credit hours, or null. Pass/fail courses (the summer training, 4 hours) are outside
        /// these rules.
        /// </summary>
        public static string? HoursProblem(int hours, bool isHumanities, bool isPassFail) =>
            isPassFail ? null
            : isHumanities && hours != HumanitiesHours ? $"A humanities course has {HumanitiesHours} credit hours (bylaw art. 25)."
            : !isHumanities && hours != StandardHours ? $"A course has {StandardHours} credit hours, or {HumanitiesHours} for humanities (bylaw arts. 24 and 25)."
            : null;

        /// <summary>
        /// Art. 15: a prerequisite's code is lower than the course's. The bylaw's own tables pair courses of the same level
        /// across departments (CS 121 needs BS 131, IT 310 needs CYS 312), so this compares levels: the prerequisite's level
        /// (the hundreds digit) must not be above the course's.
        /// </summary>
        public static bool PrerequisiteLevelAllowed(string courseCode, string requiredCode) =>
            LevelPolicy.OfCourse(requiredCode, null) <= LevelPolicy.OfCourse(courseCode, null);
    }

    /// <summary>Bylaw arts. 8, 9 and 14: the semester calendar.</summary>
    public static class CalendarPolicy
    {
        /// <summary>A regular (Fall or Spring) semester has 15 weeks of study.</summary>
        public const int RegularWeeks = 15;

        /// <summary>The optional summer semester has 8 weeks.</summary>
        public const int SummerWeeks = 8;

        /// <summary>Courses can be added and dropped in the first 2 weeks of study (art. 9).</summary>
        public const int AddDropWeeks = 2;

        /// <summary>Withdrawal (W) is allowed from the end of week 2 until the end of week 7 (art. 14).</summary>
        public const int WithdrawLastWeek = 7;

        /// <summary>The course list is announced and registration opens at least a week before study starts (art. 8).</summary>
        public const int RegistrationOpensDaysBefore = 7;

        /// <summary>The last day of a week of study, counted from the semester's first day (week 1 ends on day 7).</summary>
        public static DateOnly EndOfWeek(DateOnly start, int week) => start.AddDays(week * 7 - 1);

        /// <summary>Every rule of the calendar a semester's dates break.</summary>
        public static IEnumerable<string> Problems(Term term, DateOnly start, DateOnly end, DateOnly registrationStart,
            DateOnly addDropDeadline, DateOnly withdrawDeadline)
        {
            var latestOpening = start.AddDays(-RegistrationOpensDaysBefore);
            if (registrationStart > latestOpening)
                yield return $"Registration opens at least a week before study starts, so it can't open after {latestOpening:yyyy-MM-dd} (bylaw art. 8).";
            var weeks = term == Term.Summer ? SummerWeeks : RegularWeeks;
            if (end < EndOfWeek(start, weeks))
                yield return $"A {(term == Term.Summer ? "summer" : "regular")} semester has {weeks} weeks of study, so it can't end before {EndOfWeek(start, weeks):yyyy-MM-dd} (bylaw art. 8).";
            if (term == Term.Summer)
                yield break;
            if (addDropDeadline > EndOfWeek(start, AddDropWeeks))
                yield return $"Courses can be added and dropped only in the first {AddDropWeeks} weeks, so the add/drop deadline can't be after {EndOfWeek(start, AddDropWeeks):yyyy-MM-dd} (bylaw art. 9).";
            if (withdrawDeadline > EndOfWeek(start, WithdrawLastWeek))
                yield return $"Withdrawal closes at the end of week {WithdrawLastWeek}, so the withdrawal deadline can't be after {EndOfWeek(start, WithdrawLastWeek):yyyy-MM-dd} (bylaw art. 14).";
        }
    }

    /// <summary>Bylaw art. 7 and 26: hybrid teaching and exam length.</summary>
    public static class TeachingPolicy
    {
        public const int MinimumFaceToFacePercent = 60;
        public const int MaximumFaceToFacePercent = 70;

        /// <summary>Every final exam lasts 2 hours.</summary>
        public static readonly TimeSpan ExamLength = TimeSpan.FromHours(2);

        public static bool ExamsClash(DateTimeOffset a, DateTimeOffset b) => a < b + ExamLength && b < a + ExamLength;
    }

    /// <summary>Bylaw art. 12: honours for a graduate.</summary>
    public static class HonoursPolicy
    {
        /// <summary>"Very good" or above in the courses of every level: a GPA of at least 3.0 in each level.</summary>
        public const decimal MinimumLevelGpa = 3.0m;
    }

    /// <summary>Bylaw art. 19: grade caps and limits for retaking a course.</summary>
    public static class RetakePolicy
    {
        /// <summary>Most hours of improvement retakes of courses already passed with 2 points or more.</summary>
        public const int MaximumImprovementHours = 9;

        /// <summary>Cap when retaking a failed course: B+ the first time, C+ the second, D+ after that.</summary>
        public static LetterGrade? FailedRetakeCap(int previousFailures) => previousFailures switch
        {
            <= 0 => null,
            1 => LetterGrade.BPlus,
            2 => LetterGrade.CPlus,
            _ => LetterGrade.DPlus
        };

        /// <summary>Cap when a student whose GPA is below 2 retakes a course passed with under 2 points.</summary>
        public const LetterGrade LowPassRetakeCap = LetterGrade.B;
    }

    public static class AttendancePolicy
    {
        /// <summary>Barred when absences are more than the allowed percentage of teaching weeks.</summary>
        public static bool IsBarred(int absences, int teachingWeeks, decimal barPercent) =>
            teachingWeeks > 0 && absences * 100m / teachingWeeks > barPercent;
    }

    public static class GpaCalculator
    {
        /// <summary>Weighted average of points by credit hours, rounded to 2 decimals; 0 when there are no hours.</summary>
        public static decimal Weighted(IEnumerable<(decimal Points, int Hours)> grades)
        {
            var list = grades.ToList();
            var hours = list.Sum(g => g.Hours);
            return hours == 0 ? 0m : Math.Round(list.Sum(g => g.Points * g.Hours) / hours, 2, MidpointRounding.AwayFromZero);
        }
    }
}
