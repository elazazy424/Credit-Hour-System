using CHS.DAL.Entities;

namespace CHS.BLL.Policies
{
    public static class GradingPolicy
    {
        public const decimal MaxMidterm = 10m;
        public const decimal MaxCoursework = 20m;
        public const decimal MaxPreFinal = 10m;
        public const decimal MaxFinal = 60m;

        /// <summary>Minimum final-exam mark (out of 60) to pass.</summary>
        public const decimal MinimumFinal = 30m;

        private static readonly (decimal MinTotal, LetterGrade Letter, decimal Points)[] Scale =
        {
            (96m, LetterGrade.APlus, 4.0m),
            (92m, LetterGrade.A, 3.7m),
            (88m, LetterGrade.AMinus, 3.4m),
            (84m, LetterGrade.BPlus, 3.2m),
            (80m, LetterGrade.B, 3.0m),
            (76m, LetterGrade.BMinus, 2.8m),
            (72m, LetterGrade.CPlus, 2.6m),
            (68m, LetterGrade.C, 2.4m),
            (64m, LetterGrade.CMinus, 2.2m),
            (60m, LetterGrade.DPlus, 2.0m),
            (55m, LetterGrade.D, 1.5m),
            (50m, LetterGrade.DMinus, 1.0m),
        };

        /// <summary>
        /// Letter and points for a total out of 100. A final below <see cref="MinimumFinal"/>,
        /// or a student barred from the final, is always F with 0 points.
        /// </summary>
        public static (LetterGrade Letter, decimal Points) Calculate(decimal total, decimal final, bool examBarred = false)
        {
            if (examBarred || final < MinimumFinal)
                return (LetterGrade.F, 0m);

            foreach (var (minTotal, letter, points) in Scale)
            {
                if (total >= minTotal)
                    return (letter, points);
            }
            return (LetterGrade.F, 0m);
        }

        /// <summary>True for letters that earn credit (D- and above).</summary>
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

    public static class CreditHourPolicy
    {
        /// <summary>Hours allowed in a student's first regular semester, before any GPA exists.</summary>
        public const int FirstSemesterMaximumHours = 21;

        /// <summary>
        /// Maximum credit hours for a semester from the cumulative GPA (null = no GPA yet).
        /// Regular: GPA ≥ 3 → 21, 1 ≤ GPA &lt; 3 → 18, GPA &lt; 1 → 12; first semester 21.
        /// Summer: GPA ≥ 3 → 9, otherwise 6.
        /// </summary>
        public static int MaximumHours(decimal? cumulativeGpa, Term term)
        {
            if (term == Term.Summer)
                return cumulativeGpa >= 3m ? 9 : 6;

            if (cumulativeGpa is null)
                return FirstSemesterMaximumHours;

            return cumulativeGpa.Value switch
            {
                >= 3m => 21,
                >= 1m => 18,
                _ => 12
            };
        }
    }

    /// <summary>A weekly time block, used to detect timetable and room/instructor clashes.</summary>
    public readonly record struct TimeBlock(DayOfWeek Day, TimeOnly Start, TimeOnly End)
    {
        /// <summary>Same day and the time ranges overlap. Back-to-back blocks (10:00-12:00 and 12:00-14:00) do not overlap.</summary>
        public bool Overlaps(TimeBlock other) => Day == other.Day && Start < other.End && other.Start < End;

        public override string ToString() => $"{Day} {Start:HH\\:mm}-{End:HH\\:mm}";
    }

    public static class AcademicStandingPolicy
    {
        /// <summary>
        /// Standing after a semester. Below the probation GPA the standing gets one step worse each semester
        /// (Probation → Final warning → Dismissed); otherwise it is Good, or Dean's List for an excellent semester.
        /// </summary>
        public static AcademicStanding Next(
            AcademicStanding previous, decimal cumulativeGpa, decimal semesterGpa, int semesterGradedHours,
            CHS.BLL.Common.AcademicOptions options)
        {
            if (cumulativeGpa < options.ProbationGpa)
            {
                return previous switch
                {
                    AcademicStanding.Probation => AcademicStanding.FinalWarning,
                    AcademicStanding.FinalWarning or AcademicStanding.Dismissed => AcademicStanding.Dismissed,
                    _ => AcademicStanding.Probation
                };
            }

            return semesterGpa >= options.DeansListGpa && semesterGradedHours >= options.DeansListMinimumHours
                ? AcademicStanding.DeansList
                : AcademicStanding.Good;
        }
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
