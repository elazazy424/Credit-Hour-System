using CHS.BLL.Common;
using CHS.BLL.Policies;
using CHS.DAL.Entities;

namespace CHS.Tests
{
    public class GradingPolicyTests
    {
        [Theory]
        [InlineData(100, LetterGrade.APlus, 4.0)]
        [InlineData(97, LetterGrade.APlus, 4.0)]
        [InlineData(96.99, LetterGrade.A, 4.0)]
        [InlineData(93, LetterGrade.A, 4.0)]
        [InlineData(89, LetterGrade.AMinus, 3.7)]
        [InlineData(84, LetterGrade.BPlus, 3.3)]
        [InlineData(80, LetterGrade.B, 3.0)]
        [InlineData(76, LetterGrade.BMinus, 2.7)]
        [InlineData(73, LetterGrade.CPlus, 2.3)]
        [InlineData(70, LetterGrade.C, 2.0)]
        [InlineData(67, LetterGrade.CMinus, 1.7)]
        [InlineData(64, LetterGrade.DPlus, 1.3)]
        [InlineData(60, LetterGrade.D, 1.0)]
        [InlineData(59.99, LetterGrade.F, 0.0)]
        public void Calculate_UsesTheBylawScale(decimal total, LetterGrade letter, decimal points)
        {
            var result = GradingPolicy.Calculate(total);
            Assert.Equal(letter, result.Letter);
            Assert.Equal(points, result.Points);
        }

        [Fact]
        public void Calculate_NoMinimumFinal_TotalDecides() =>
            Assert.Equal(LetterGrade.B, GradingPolicy.Calculate(80).Letter); // e.g. 40 coursework + 40 final

        [Fact]
        public void Calculate_BarredFromExam_IsF() =>
            Assert.Equal(LetterGrade.F, GradingPolicy.Calculate(95, examBarred: true).Letter);

        [Theory]
        [InlineData(LetterGrade.A, LetterGrade.BPlus, LetterGrade.BPlus, 3.3)]
        [InlineData(LetterGrade.C, LetterGrade.BPlus, LetterGrade.C, 2.0)]
        [InlineData(LetterGrade.F, LetterGrade.DPlus, LetterGrade.F, 0.0)]
        [InlineData(LetterGrade.AMinus, LetterGrade.B, LetterGrade.B, 3.0)]
        public void ApplyCap_LowersOnlyBetterLetters(LetterGrade earned, LetterGrade cap, LetterGrade expected, decimal points)
        {
            var result = GradingPolicy.ApplyCap((earned, GradingPolicy.PointsOf(earned)), cap);
            Assert.Equal(expected, result.Letter);
            Assert.Equal(points, result.Points);
        }

        [Fact]
        public void Limits_DependOnPracticalExam()
        {
            Assert.Equal(20m, GradingPolicy.MaxCoursework(hasPracticalExam: false));
            Assert.Equal(10m, GradingPolicy.MaxCoursework(hasPracticalExam: true));
            Assert.Equal(40m, GradingPolicy.MaxMidterm + GradingPolicy.MaxCoursework(true) + GradingPolicy.MaxPracticalExam);
            Assert.Equal(40m, GradingPolicy.MaxMidterm + GradingPolicy.MaxCoursework(false));
        }

        [Theory]
        [InlineData(LetterGrade.A, true, true)]
        [InlineData(LetterGrade.D, true, true)]
        [InlineData(LetterGrade.F, false, true)]
        [InlineData(LetterGrade.W, false, false)]
        [InlineData(LetterGrade.I, false, false)]
        [InlineData(LetterGrade.P, true, false)]
        [InlineData(LetterGrade.NP, false, false)]
        public void PassingAndGpa(LetterGrade letter, bool passing, bool countsInGpa)
        {
            Assert.Equal(passing, GradingPolicy.IsPassing(letter));
            Assert.Equal(countsInGpa, GradingPolicy.CountsInGpa(letter));
        }

        [Fact]
        public void Display_UsesSigns() => Assert.Equal("B+", GradingPolicy.Display(LetterGrade.BPlus));
    }

    public class BylawPolicyTests
    {
        [Theory]
        [InlineData(60, false, LetterGrade.P)]
        [InlineData(59.5, false, LetterGrade.NP)]
        [InlineData(90, true, LetterGrade.NP)]
        public void PassFail(decimal total, bool barred, LetterGrade expected) => Assert.Equal(expected, GradingPolicy.PassFail(total, barred));

        [Theory]
        [InlineData(3.5, "Excellent")]
        [InlineData(3.49, "VeryGood")]
        [InlineData(3.0, "VeryGood")]
        [InlineData(2.5, "Good")]
        [InlineData(2.0, "Pass")]
        [InlineData(1.0, "Weak")]
        [InlineData(0.99, "VeryWeak")]
        public void Rating(decimal gpa, string rating) => Assert.Equal(rating, RatingPolicy.Of(gpa));

        [Theory]
        [InlineData(Term.Fall, 135, 0, false, 9)]
        [InlineData(Term.Fall, 135, 130, false, 5)]   // graduating: only the hours left
        [InlineData(Term.Fall, 135, 0, true, 0)]      // the board's exception
        [InlineData(Term.Summer, 135, 0, false, 0)]
        public void MinimumHours(Term term, int required, int earned, bool exception, int expected) =>
            Assert.Equal(expected, CreditHourPolicy.MinimumHoursFor(term, required, earned, exception));

        [Fact]
        public void IncompleteDeadline_IsTheEndOfTheNextAcademicYear()
        {
            Assert.Equal(new DateOnly(2028, 7, 31), IncompletePolicy.Deadline(Term.Fall, 2026));
            Assert.Equal(new DateOnly(2028, 7, 31), IncompletePolicy.Deadline(Term.Spring, 2027));
        }

        [Fact]
        public void Transfers_StopAtSeventyFivePercent()
        {
            Assert.True(TransferPolicy.Allowed(100, 135));
            Assert.False(TransferPolicy.Allowed(102, 135));
        }

        [Fact]
        public void Exams_LastTwoHours()
        {
            var nine = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
            Assert.True(TeachingPolicy.ExamsClash(nine, nine.AddHours(1)));
            Assert.False(TeachingPolicy.ExamsClash(nine, nine.AddHours(2)));
        }
    }

    public class CreditHourPolicyTests
    {
        [Theory]
        [InlineData(null, Term.Fall, 18)]
        [InlineData(3.0, Term.Fall, 21)]
        [InlineData(2.99, Term.Spring, 18)]
        [InlineData(2.0, Term.Fall, 18)]
        [InlineData(1.99, Term.Fall, 15)]
        [InlineData(1.0, Term.Fall, 15)]
        [InlineData(0.99, Term.Fall, 12)]
        [InlineData(3.0, Term.Summer, 9)]
        [InlineData(2.5, Term.Summer, 6)]
        [InlineData(null, Term.Summer, 6)]
        public void MaximumHours(double? gpa, Term term, int expected) =>
            Assert.Equal(expected, CreditHourPolicy.MaximumHours((decimal?)gpa, term));

        [Fact]
        public void GraduatingSemester_Allows21()
        {
            Assert.True(CreditHourPolicy.IsGraduating(135, 120));
            Assert.False(CreditHourPolicy.IsGraduating(135, 110));
            Assert.Equal(21, CreditHourPolicy.MaximumHours(1.5m, Term.Fall, graduating: true));
            Assert.Equal(6, CreditHourPolicy.MaximumHours(1.5m, Term.Summer, graduating: true));
        }
    }

    public class LevelPolicyTests
    {
        [Theory]
        [InlineData(0, 1)]
        [InlineData(31, 1)]
        [InlineData(32, 2)]
        [InlineData(66, 3)]
        [InlineData(101, 3)]
        [InlineData(102, 4)]
        public void Level_FromHoursPassed(int hours, int level) => Assert.Equal(level, LevelPolicy.For(hours));

        [Theory]
        [InlineData("CYS 311", 0, 3)]
        [InlineData("CS101", 0, 1)]
        [InlineData("CS 101", 2, 2)]
        public void CourseLevel_FromPlanOrCode(string code, int planLevel, int level) => Assert.Equal(level, LevelPolicy.OfCourse(code, planLevel));
    }

    public class RetakePolicyTests
    {
        [Theory]
        [InlineData(0, null)]
        [InlineData(1, LetterGrade.BPlus)]
        [InlineData(2, LetterGrade.CPlus)]
        [InlineData(3, LetterGrade.DPlus)]
        [InlineData(5, LetterGrade.DPlus)]
        public void FailedRetakeCap(int failures, LetterGrade? cap) => Assert.Equal(cap, RetakePolicy.FailedRetakeCap(failures));
    }

    public class TimeBlockTests
    {
        private static TimeBlock B(DayOfWeek d, int from, int to) => new(d, new TimeOnly(from, 0), new TimeOnly(to, 0));

        [Fact] public void Overlapping_SameDay() => Assert.True(B(DayOfWeek.Sunday, 8, 10).Overlaps(B(DayOfWeek.Sunday, 9, 11)));
        [Fact] public void BackToBack_DoesNotOverlap() => Assert.False(B(DayOfWeek.Sunday, 8, 10).Overlaps(B(DayOfWeek.Sunday, 10, 12)));
        [Fact] public void OtherDay_DoesNotOverlap() => Assert.False(B(DayOfWeek.Sunday, 8, 10).Overlaps(B(DayOfWeek.Monday, 8, 10)));
        [Fact] public void Contained_Overlaps() => Assert.True(B(DayOfWeek.Sunday, 8, 12).Overlaps(B(DayOfWeek.Sunday, 9, 10)));
    }

    public class AcademicStandingPolicyTests
    {
        private static AcademicStandingPolicy.WarningState Run(params bool[] warnings)
        {
            var state = new AcademicStandingPolicy.WarningState(0, 0);
            foreach (var warned in warnings)
                state = AcademicStandingPolicy.Next(state, warned, Term.Fall);
            return state;
        }

        [Fact]
        public void NoWarning_InFirstSemesterOrSummer()
        {
            Assert.False(AcademicStandingPolicy.IsWarning(1.2m, firstSemester: true, Term.Fall, 2m));
            Assert.False(AcademicStandingPolicy.IsWarning(1.2m, firstSemester: false, Term.Summer, 2m));
            Assert.True(AcademicStandingPolicy.IsWarning(1.99m, firstSemester: false, Term.Spring, 2m));
            Assert.False(AcademicStandingPolicy.IsWarning(2.0m, firstSemester: false, Term.Spring, 2m));
        }

        [Fact]
        public void LevelOne_DismissedAfterFourInARow()
        {
            Assert.Equal(AcademicStanding.Probation, AcademicStandingPolicy.Standing(Run(true, true), true, 1));
            Assert.Equal(AcademicStanding.FinalWarning, AcademicStandingPolicy.Standing(Run(true, true, true), true, 1));
            Assert.Equal(AcademicStanding.Dismissed, AcademicStandingPolicy.Standing(Run(true, true, true, true), true, 1));
        }

        [Fact]
        public void HigherLevel_DismissedAfterSixInARow()
        {
            Assert.Equal(AcademicStanding.Probation, AcademicStandingPolicy.Standing(Run(true, true, true, true), true, 2));
            Assert.Equal(AcademicStanding.Dismissed, AcademicStandingPolicy.Standing(Run(true, true, true, true, true, true), true, 2));
        }

        [Fact]
        public void SixWarningsInAll_Dismiss_EvenWithGapsBetween()
        {
            var state = Run(true, true, false, true, true, false, true);
            Assert.Equal(5, state.Total);
            Assert.Equal(AcademicStanding.FinalWarning, AcademicStandingPolicy.Standing(state, true, 2));
            Assert.Equal(AcademicStanding.Dismissed, AcademicStandingPolicy.Standing(AcademicStandingPolicy.Next(state, true, Term.Spring), true, 2));
        }

        [Fact]
        public void ClearSemester_IsGood_AndResetsTheRun()
        {
            var state = Run(true, true, false);
            Assert.Equal(0, state.Consecutive);
            Assert.Equal(AcademicStanding.Good, AcademicStandingPolicy.Standing(state, false, 1));
        }

        [Fact]
        public void FinalChance_NeedsEightyPercentOfHours()
        {
            Assert.True(AcademicStandingPolicy.EligibleForFinalChance(108, 135));
            Assert.False(AcademicStandingPolicy.EligibleForFinalChance(107, 135));
        }
    }

    public class AttendanceAndGpaTests
    {
        [Theory]
        [InlineData(3, false)]   // 20 % of 15 weeks: attended 80 %
        [InlineData(4, true)]    // 26.7 %: attended under 75 %
        public void ExamBar(int absences, bool barred) => Assert.Equal(barred, AttendancePolicy.IsBarred(absences, 15, 25m));

        [Fact]
        public void WeightedGpa() => Assert.Equal(3.25m, GpaCalculator.Weighted(new[] { (4.0m, 3), (2.5m, 3) }));

        [Fact]
        public void WeightedGpa_NoHours_IsZero() => Assert.Equal(0m, GpaCalculator.Weighted(Array.Empty<(decimal, int)>()));
    }
}
