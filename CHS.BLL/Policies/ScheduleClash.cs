using System.Globalization;

namespace CHS.BLL.Policies
{
    /// <summary>A weekly lecture slot used to detect timetable clashes.</summary>
    public sealed record LectureSlot(string Day, int IntervalId, string? Start, string? End);

    public static class ScheduleClash
    {
        private static readonly string[] TimeFormats =
        {
            "H:mm", "HH:mm", "h:mm tt", "hh:mm tt", "h tt", "%H", "H.mm", "HH.mm"
        };

        /// <summary>
        /// Two slots clash when they are on the same day and either use the same interval
        /// or their start/end times overlap.
        /// </summary>
        public static bool Clashes(LectureSlot a, LectureSlot b)
        {
            if (!string.Equals(a.Day?.Trim(), b.Day?.Trim(), StringComparison.OrdinalIgnoreCase))
                return false;

            if (a.IntervalId == b.IntervalId)
                return true;

            if (TryParse(a.Start, out var aStart) && TryParse(a.End, out var aEnd) &&
                TryParse(b.Start, out var bStart) && TryParse(b.End, out var bEnd))
            {
                return aStart < bEnd && bStart < aEnd;
            }

            return false;
        }

        public static LectureSlot? FindClash(IEnumerable<LectureSlot> newSlots, IEnumerable<LectureSlot> existingSlots)
        {
            var existing = existingSlots.ToList();
            foreach (var slot in newSlots)
            {
                var clash = existing.FirstOrDefault(e => Clashes(slot, e));
                if (clash != null)
                    return clash;
            }
            return null;
        }

        public static bool TryParse(string? value, out TimeSpan time)
        {
            time = default;
            if (string.IsNullOrWhiteSpace(value))
                return false;

            if (DateTime.TryParseExact(value.Trim(), TimeFormats, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsed))
            {
                time = parsed.TimeOfDay;
                return true;
            }

            return false;
        }
    }
}
