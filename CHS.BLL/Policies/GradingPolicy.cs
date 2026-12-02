namespace CHS.BLL.Policies
{
    public static class GradingPolicy
    {
        /// <summary>Minimum final-exam grade (out of 60) needed to pass a course.</summary>
        public const decimal MinimumFinalGrade = 30m;

        /// <summary>Minimum total grade (out of 100) needed to pass a course.</summary>
        public const decimal MinimumTotalGrade = 50m;

        /// <summary>Letter grades that do not count as a finished course.</summary>
        public static readonly string[] NotPassedLetters = { "F", "U", "W" };

        private static readonly (decimal MinTotal, string Letter, decimal Points)[] Scale =
        {
            (96m, "A+", 4.0m),
            (92m, "A", 3.7m),
            (88m, "A-", 3.4m),
            (84m, "B+", 3.2m),
            (80m, "B", 3.0m),
            (76m, "B-", 2.8m),
            (72m, "C+", 2.6m),
            (68m, "C", 2.4m),
            (64m, "C-", 2.2m),
            (60m, "D+", 2.0m),
            (55m, "D", 1.5m),
            (50m, "D-", 1.0m),
        };

        /// <summary>
        /// Returns the letter grade and grade points for a course result.
        /// A final grade below <see cref="MinimumFinalGrade"/> is always an F with 0 points.
        /// </summary>
        public static (string Letter, decimal Points) Calculate(decimal totalGrade, decimal finalGrade)
        {
            if (finalGrade < MinimumFinalGrade)
                return ("F", 0m);

            foreach (var (minTotal, letter, points) in Scale)
            {
                if (totalGrade >= minTotal)
                    return (letter, points);
            }

            return ("F", 0m);
        }

        public static bool IsPassed(string letterGrade) =>
            !string.IsNullOrEmpty(letterGrade) && !NotPassedLetters.Contains(letterGrade);
    }
}
