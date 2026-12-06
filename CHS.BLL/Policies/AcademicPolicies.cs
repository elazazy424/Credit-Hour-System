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

        /// <summary>Points of a letter on the scale (0 for F, W and I).</summary>
        public static decimal PointsOf(LetterGrade letter) =>
            Scale.Where(s => s.Letter == letter).Select(s => s.Points).FirstOrDefault();

        /// <summary>
        /// Applies a retake cap: a better letter is lowered to the cap (with the cap's points). F stays F.
        /// Letters are ordered best first, so a smaller enum value is a better grade.
        /// </summary>
        public static (LetterGrade Letter, decimal Points) ApplyCap((LetterGrade Letter, decimal Points) grade, LetterGrade? cap) =>
            cap is LetterGrade c && grade.Letter < c && grade.Letter != LetterGrade.F ? (c, PointsOf(c)) : grade;

        /// <summary>True for letters that earn credit (D and above).</summary>
        public static bool IsPassing(LetterGrade? letter) =>
            letter is not null and not LetterGrade.F and not LetterGrade.W and not LetterGrade.I;

        /// <summary>True for letters that count in the GPA (everything except W and I).</summary>
        public static bool CountsInGpa(LetterGrade? letter) =>
            letter is not null and not LetterGrade.W and not LetterGrade.I;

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
