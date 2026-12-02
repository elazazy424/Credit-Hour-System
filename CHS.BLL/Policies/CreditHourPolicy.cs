namespace CHS.BLL.Policies
{
    public static class CreditHourPolicy
    {
        /// <summary>Hours allowed in a student's first semester, before any GPA exists.</summary>
        public const int FirstSemesterMaximumHours = 21;

        public static bool IsSummer(string semesterTitle) =>
            semesterTitle?.Contains("Summer", StringComparison.OrdinalIgnoreCase) == true;

        /// <summary>
        /// Maximum credit hours a student may register in a semester, based on accumulative GPA.
        /// Regular semester: GPA ≥ 3 → 21, 1 ≤ GPA &lt; 3 → 18, GPA &lt; 1 → 12.
        /// Summer semester: GPA ≥ 3 → 9, otherwise 6.
        /// </summary>
        public static int MaximumHours(decimal accumulativeGpa, bool isSummer)
        {
            if (isSummer)
                return accumulativeGpa >= 3m ? 9 : 6;

            if (accumulativeGpa >= 3m) return 21;
            if (accumulativeGpa >= 1m) return 18;
            return 12;
        }
    }
}
