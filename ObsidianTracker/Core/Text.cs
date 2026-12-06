using System;
using System.Globalization;

namespace ObsidianTracker.Core
{
    /// <summary>Number and text formatting shared by the tabs.</summary>
    public static class Text
    {
        public static string Lower(string s) => (s ?? "").ToLowerInvariant();

        /// <summary>JavaScript Math.round: halves round up.</summary>
        public static double JsRound(double x) => Math.Floor(x + 0.5);

        /// <summary>Copper to gold with 2 decimals.</summary>
        public static double Gold(double copper) => JsRound(copper / 100) / 100;

        /// <summary>Thousands separators (en-US).</summary>
        public static string N(long n) => n.ToString("#,0", CultureInfo.InvariantCulture);

        /// <summary>"3h 05m", or "2d 4h" past a day.</summary>
        public static string Until(double ms)
        {
            var m = (long)Math.Max(0, Math.Floor(ms / 60000));
            var h = m / 60;
            return h >= 24 ? (h / 24) + "d " + (h % 24) + "h" : h + "h " + (m % 60).ToString("00") + "m";
        }

        /// <summary>"45 min" under an hour, else "1h 05m".</summary>
        public static string InMinutes(long mins) => mins < 60 ? mins + " min" : (mins / 60) + "h " + (mins % 60).ToString("00") + "m";
    }

    public static class Time
    {
        private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static long ToUnixMs(DateTime utc) => (long)(utc - Epoch).TotalMilliseconds;
        public static DateTime FromUnixMs(double ms) => Epoch.AddMilliseconds(ms);

        /// <summary>The reset day of an instant: "yyyy-MM-dd" in UTC.</summary>
        public static string UtcDay(DateTime utc) => utc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        public static string Local(DateTime utc, TimeZoneInfo tz, string format) =>
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz).ToString(format, CultureInfo.InvariantCulture);

        public static DateTime DayStart(DateTime utc) => new DateTime(utc.Year, utc.Month, utc.Day, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>Next daily reset (00:00 UTC).</summary>
        public static DateTime NextDailyReset(DateTime utc) => DayStart(utc).AddDays(1);

        /// <summary>Next weekly reset (Monday 07:30 UTC).</summary>
        public static DateTime NextWeeklyReset(DateTime utc)
        {
            var dow = ((int)utc.DayOfWeek + 6) % 7; // Monday = 0
            var wk = DayStart(utc).AddDays(-dow).AddHours(7.5);
            return wk <= utc ? wk.AddDays(7) : wk;
        }
    }
}
