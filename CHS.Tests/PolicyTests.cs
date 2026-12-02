using CHS.BLL.Common;
using CHS.BLL.Policies;
using CHS.DAL.Entities;

namespace CHS.Tests
{
    public class GradingPolicyTests
    {
        [Theory]
        [InlineData(100, 60, LetterGrade.APlus, 4.0)]
        [InlineData(96, 50, LetterGrade.APlus, 4.0)]
        [InlineData(95.99, 50, LetterGrade.A, 3.7)]
        [InlineData(80, 40, LetterGrade.B, 3.0)]
        [InlineData(60, 35, LetterGrade.DPlus, 2.0)]
        [InlineData(50, 30, LetterGrade.DMinus, 1.0)]
        [InlineData(49.99, 30, LetterGrade.F, 0.0)]
        public void Calculate_UsesTheScale(decimal total, decimal final, LetterGrade letter, decimal points)
        {
            var result = GradingPolicy.Calculate(total, final);
            Assert.Equal(letter, result.Letter);
            Assert.Equal(points, result.Points);
        }

        [Fact]
        public void Calculate_FinalBelowMinimum_IsF() =>
            Assert.Equal(LetterGrade.F, GradingPolicy.Calculate(90, 29).Letter);

        [Fact]
        public void Calculate_BarredFromExam_IsF() =>
            Assert.Equal(LetterGrade.F, GradingPolicy.Calculate(95, 60, examBarred: true).Letter);

        [Theory]
        [InlineData(LetterGrade.A, true, true)]
        [InlineData(LetterGrade.DMinus, true, true)]
        [InlineData(LetterGrade.F, false, true)]
        [InlineData(LetterGrade.W, false, false)]
        [InlineData(LetterGrade.I, false, false)]
        public void PassingAndGpa(LetterGrade letter, bool passing, bool countsInGpa)
        {
            Assert.Equal(passing, GradingPolicy.IsPassing(letter));
            Assert.Equal(countsInGpa, GradingPolicy.CountsInGpa(letter));
        }

        [Fact]
        public void Display_UsesSigns() => Assert.Equal("B+", GradingPolicy.Display(LetterGrade.BPlus));
    }

    public class CreditHourPolicyTests
    {
        [Theory]
        [InlineData(null, Term.Fall, 21)]
        [InlineData(3.0, Term.Fall, 21)]
        [InlineData(2.99, Term.Spring, 18)]
        [InlineData(1.0, Term.Fall, 18)]
        [InlineData(0.99, Term.Fall, 12)]
        [InlineData(3.0, Term.Summer, 9)]
        [InlineData(2.5, Term.Summer, 6)]
        [InlineData(null, Term.Summer, 6)]
        public void MaximumHours(double? gpa, Term term, int expected) =>
            Assert.Equal(expected, CreditHourPolicy.MaximumHours((decimal?)gpa, term));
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
        private static readonly AcademicOptions Options = new();

        [Fact]
        public void LowGpa_GetsWorseEachSemester()
        {
            var s1 = AcademicStandingPolicy.Next(AcademicStanding.Good, 1.5m, 1.5m, 15, Options);
            var s2 = AcademicStandingPolicy.Next(s1, 1.6m, 1.7m, 15, Options);
            var s3 = AcademicStandingPolicy.Next(s2, 1.7m, 1.8m, 15, Options);
            Assert.Equal(new[] { AcademicStanding.Probation, AcademicStanding.FinalWarning, AcademicStanding.Dismissed }, new[] { s1, s2, s3 });
        }

        [Fact]
        public void Recovering_ReturnsToGood() =>
            Assert.Equal(AcademicStanding.Good, AcademicStandingPolicy.Next(AcademicStanding.Probation, 2.1m, 2.6m, 15, Options));

        [Fact]
        public void DeansList_NeedsGpaAndHours()
        {
            Assert.Equal(AcademicStanding.DeansList, AcademicStandingPolicy.Next(AcademicStanding.Good, 3.6m, 3.8m, 12, Options));
            Assert.Equal(AcademicStanding.Good, AcademicStandingPolicy.Next(AcademicStanding.Good, 3.6m, 3.8m, 9, Options));
        }
    }

    public class AttendanceAndGpaTests
    {
        [Theory]
        [InlineData(3, false)]   // 21.4 %
        [InlineData(4, true)]    // 28.6 %
        public void ExamBar(int absences, bool barred) => Assert.Equal(barred, AttendancePolicy.IsBarred(absences, 14, 25m));

        [Fact]
        public void WeightedGpa() => Assert.Equal(3.25m, GpaCalculator.Weighted(new[] { (4.0m, 3), (2.5m, 3) }));

        [Fact]
        public void WeightedGpa_NoHours_IsZero() => Assert.Equal(0m, GpaCalculator.Weighted(Array.Empty<(decimal, int)>()));
    }
}
