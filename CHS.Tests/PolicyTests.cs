using CHS.BLL.Policies;

namespace CHS.Tests
{
    public class GradingPolicyTests
    {
        [Theory]
        [InlineData(100, 60, "A+", 4.0)]
        [InlineData(96, 50, "A+", 4.0)]
        [InlineData(95.99, 50, "A", 3.7)]
        [InlineData(80, 40, "B", 3.0)]
        [InlineData(60, 35, "D+", 2.0)]
        [InlineData(50, 30, "D-", 1.0)]
        [InlineData(49.99, 30, "F", 0.0)]
        public void Calculate_ReturnsLetterAndPointsFromTotal(decimal total, decimal final, string letter, decimal points)
        {
            var result = GradingPolicy.Calculate(total, final);

            Assert.Equal(letter, result.Letter);
            Assert.Equal(points, result.Points);
        }

        [Fact]
        public void Calculate_FinalBelow30_IsFWithZeroPoints_EvenWithHighTotal()
        {
            var result = GradingPolicy.Calculate(totalGrade: 90, finalGrade: 29);

            Assert.Equal("F", result.Letter);
            Assert.Equal(0m, result.Points);
        }

        [Theory]
        [InlineData("A", true)]
        [InlineData("D-", true)]
        [InlineData("F", false)]
        [InlineData("U", false)]
        [InlineData("W", false)]
        [InlineData("", false)]
        public void IsPassed(string letter, bool expected) =>
            Assert.Equal(expected, GradingPolicy.IsPassed(letter));
    }

    public class CreditHourPolicyTests
    {
        [Theory]
        [InlineData(3.5, 21)]
        [InlineData(3.0, 21)]
        [InlineData(2.5, 18)]
        [InlineData(1.0, 18)]
        [InlineData(0.99, 12)] // previously no limit was set for GPA below 1
        [InlineData(0.0, 12)]
        public void MaximumHours_RegularSemester(decimal gpa, int expected) =>
            Assert.Equal(expected, CreditHourPolicy.MaximumHours(gpa, isSummer: false));

        [Theory]
        [InlineData(3.2, 9)]
        [InlineData(2.9, 6)]
        [InlineData(0.0, 6)]
        public void MaximumHours_Summer(decimal gpa, int expected) =>
            Assert.Equal(expected, CreditHourPolicy.MaximumHours(gpa, isSummer: true));

        [Theory]
        [InlineData("Summer 2025", true)]
        [InlineData("summer-2025", true)]
        [InlineData("Fall 2025", false)]
        public void IsSummer(string title, bool expected) =>
            Assert.Equal(expected, CreditHourPolicy.IsSummer(title));
    }

    public class ScheduleClashTests
    {
        [Fact]
        public void SameDayAndInterval_Clashes() =>
            Assert.True(ScheduleClash.Clashes(new LectureSlot("Sunday", 1, null, null), new LectureSlot("sunday", 1, null, null)));

        [Fact]
        public void DifferentDay_DoesNotClash() =>
            Assert.False(ScheduleClash.Clashes(new LectureSlot("Sunday", 1, "08:00", "10:00"), new LectureSlot("Monday", 1, "08:00", "10:00")));

        [Fact]
        public void OverlappingTimes_Clash() =>
            Assert.True(ScheduleClash.Clashes(new LectureSlot("Sunday", 1, "08:00", "10:00"), new LectureSlot("Sunday", 2, "09:30", "11:00")));

        [Fact]
        public void BackToBackTimes_DoNotClash() =>
            Assert.False(ScheduleClash.Clashes(new LectureSlot("Sunday", 1, "08:00", "10:00"), new LectureSlot("Sunday", 2, "10:00", "12:00")));

        [Fact]
        public void UnparseableTimes_OnlyClashOnSameInterval() =>
            Assert.False(ScheduleClash.Clashes(new LectureSlot("Sunday", 1, "first", "second"), new LectureSlot("Sunday", 2, "first", "second")));

        [Theory]
        [InlineData("8:30", 8, 30)]
        [InlineData("14:00", 14, 0)]
        [InlineData("2:00 PM", 14, 0)]
        [InlineData("8.30", 8, 30)]
        public void TryParse_AcceptsCommonFormats(string value, int hours, int minutes)
        {
            Assert.True(ScheduleClash.TryParse(value, out var time));
            Assert.Equal(new TimeSpan(hours, minutes, 0), time);
        }
    }
}
