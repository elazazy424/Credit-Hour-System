namespace CHS.BLL.Common
{
    /// <summary>University rules that differ between institutions. Bound from the "Academic" config section.</summary>
    public sealed class AcademicOptions
    {
        /// <summary>Printed at the top of transcripts and certificates.</summary>
        public string UniversityName { get; set; } = "University";

        /// <summary>When true, new enrollments wait for the student's advisor to approve them.</summary>
        public bool RequireAdvisorApproval { get; set; } = true;

        /// <summary>Number of teaching weeks in a regular semester.</summary>
        public int TeachingWeeks { get; set; } = 14;

        /// <summary>Students absent for more than this percentage of weeks are barred from the final exam.</summary>
        public decimal AbsenceBarPercent { get; set; } = 25m;

        /// <summary>Cumulative GPA below this puts a student on probation.</summary>
        public decimal ProbationGpa { get; set; } = 2.0m;

        /// <summary>Semester GPA needed for the Dean's List.</summary>
        public decimal DeansListGpa { get; set; } = 3.5m;

        /// <summary>Minimum graded hours in the semester for the Dean's List.</summary>
        public int DeansListMinimumHours { get; set; } = 12;

        /// <summary>Time zone used to decide "today" for registration and withdraw deadlines (e.g. "Africa/Cairo").</summary>
        public string TimeZoneId { get; set; } = "UTC";

        public DateOnly Today(TimeProvider clock)
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        }
    }
}
