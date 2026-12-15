using System;

namespace Samaz.Observatory.Astronomy
{
    /// <summary>When a place moves its clock one hour forward for the summer.</summary>
    public enum DaylightSavingRule
    {
        /// <summary>The same offset all year (Ecuador, Japan, Argentina).</summary>
        None,
        /// <summary>Last Sunday of March to last Sunday of October, at 01:00 UTC (EU, UK, Norway).</summary>
        EuropeanUnion,
        /// <summary>First Sunday of October to first Sunday of April, at 02:00 standard time (New South Wales).</summary>
        AustraliaSouthEast,
        /// <summary>
        /// Mexico's summer time, 1996 to 2022: first Sunday of April to last Sunday of October at
        /// 02:00 local (2001: first Sunday of May to last Sunday of September). None before 1996
        /// nor since the Ley de los Husos Horarios (October 2022).
        /// </summary>
        Mexico
    }

    /// <summary>
    /// The civil clock of the observer's place. Every astronomical calculation stays in UTC
    /// (<see cref="ObservationContext"/>); this only turns an instant into the hour a child would
    /// read on a wall clock there, and back. Local times are <see cref="DateTimeKind.Unspecified"/>.
    /// </summary>
    public static class LocalTime
    {
        /// <summary>
        /// Offset of the clock at <paramref name="location"/> from UTC at the instant
        /// <paramref name="utc"/>. The built-in places use their real time zones; anywhere else
        /// gets the nautical zone of its longitude (one hour per 15°).
        /// </summary>
        public static TimeSpan UtcOffset(GeoCoordinate location, DateTime utc)
        {
            if (BuiltInSkyLocations.TryFindDefinition(location, out BuiltInSkyLocationDefinition definition))
            {
                return UtcOffset(definition.StandardUtcOffsetHours, definition.DaylightRule, utc);
            }

            return TimeSpan.FromHours(Math.Round(location.LongitudeDegrees / 15d));
        }

        public static TimeSpan UtcOffset(double standardUtcOffsetHours, DaylightSavingRule rule, DateTime utc)
        {
            TimeSpan standard = TimeSpan.FromHours(standardUtcOffsetHours);
            return IsDaylightSaving(rule, standard, AsUtc(utc)) ? standard + TimeSpan.FromHours(1d) : standard;
        }

        /// <summary>The wall-clock time at <paramref name="location"/> for the instant <paramref name="utc"/>.</summary>
        public static DateTime ToLocal(DateTime utc, GeoCoordinate location)
        {
            DateTime instant = AsUtc(utc);
            return DateTime.SpecifyKind(instant + UtcOffset(location, instant), DateTimeKind.Unspecified);
        }

        /// <summary>
        /// The UTC instant at which the clock at <paramref name="location"/> shows
        /// <paramref name="local"/>. In the hour skipped when summer time starts the clock never
        /// shows that time; the result then falls an hour later, as a real clock would.
        /// </summary>
        public static DateTime ToUtc(DateTime local, GeoCoordinate location)
        {
            DateTime wall = DateTime.SpecifyKind(local, DateTimeKind.Utc);
            // The offset depends on the instant itself: guess with the standard offset, then
            // correct once with the offset in force at the guess.
            DateTime guess = wall - UtcOffset(location, wall);
            return wall - UtcOffset(location, guess);
        }

        private static bool IsDaylightSaving(DaylightSavingRule rule, TimeSpan standard, DateTime utc)
        {
            switch (rule)
            {
                case DaylightSavingRule.EuropeanUnion:
                {
                    DateTime start = LastSunday(utc.Year, 3).AddHours(1d);
                    DateTime end = LastSunday(utc.Year, 10).AddHours(1d);
                    return utc >= start && utc < end;
                }

                case DaylightSavingRule.AustraliaSouthEast:
                {
                    // Southern summer: on from October until April of the next year.
                    DateTime standardClock = utc + standard;
                    DateTime end = FirstSunday(utc.Year, 4).AddHours(2d);
                    DateTime start = FirstSunday(utc.Year, 10).AddHours(2d);
                    return standardClock < end || standardClock >= start;
                }

                case DaylightSavingRule.Mexico:
                {
                    DateTime standardClock = utc + standard;
                    int year = standardClock.Year;
                    if (year < 1996 || year > 2022)
                    {
                        return false;
                    }

                    // On at 02:00 standard time, off at 02:00 summer time (01:00 standard).
                    DateTime start = (year == 2001 ? FirstSunday(year, 5) : FirstSunday(year, 4)).AddHours(2d);
                    DateTime end = (year == 2001 ? LastSunday(year, 9) : LastSunday(year, 10)).AddHours(1d);
                    return standardClock >= start && standardClock < end;
                }

                default:
                    return false;
            }
        }

        private static DateTime LastSunday(int year, int month)
        {
            DateTime day = new DateTime(year, month, DateTime.DaysInMonth(year, month), 0, 0, 0, DateTimeKind.Utc);
            return day.AddDays(-(int)day.DayOfWeek);
        }

        private static DateTime FirstSunday(int year, int month)
        {
            DateTime day = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
            return day.AddDays((7 - (int)day.DayOfWeek) % 7);
        }

        private static DateTime AsUtc(DateTime time)
        {
            if (time.Kind == DateTimeKind.Unspecified)
            {
                throw new ArgumentException("La fecha debe indicar UTC.", nameof(time));
            }

            return time.ToUniversalTime();
        }
    }
}
