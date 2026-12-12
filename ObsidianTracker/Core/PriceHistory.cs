// Daily buy-order price history per material: sparkline series and the cheaper-than-usual check.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// One buy-order price per tradable material per UTC day (the day's last refresh), kept in state.json for
    /// <see cref="MaxDays"/> days: a sparkline per row, and a "cheaper than usual" mark when today's price is
    /// 10% or more under the median of the days before it.
    /// </summary>
    public static class PriceHistory
    {
        /// <summary>Days of prices kept.</summary>
        public const int MaxDays = 90;
        /// <summary>Days drawn in a sparkline.</summary>
        public const int SparkDays = 30;
        /// <summary>A price at or under this share of the median counts as cheap.</summary>
        public const double CheapRatio = 0.9;
        /// <summary>Days of history needed before the cheap mark can show.</summary>
        public const int MinDays = 5;

        /// <summary>Puts today's buy prices in place of today's earlier ones and drops days past <see cref="MaxDays"/>.</summary>
        public static void Record(Dictionary<string, Dictionary<string, long>> prices, string day, IEnumerable<MaterialRow> mats)
        {
            var today = new Dictionary<string, long>();
            foreach (var m in mats) if (m.Tradable && (m.Order ?? m.Buy) is long o && o > 0) today[m.Key] = o;
            if (today.Count == 0) return;
            prices[day] = today;
            foreach (var old in prices.Keys.OrderByDescending(d => d, StringComparer.Ordinal).Skip(MaxDays).ToList()) prices.Remove(old);
        }

        /// <summary>The last <paramref name="days"/> daily prices of a material, oldest first (days without one are skipped).</summary>
        public static List<long> Series(IDictionary<string, Dictionary<string, long>> prices, string key, int days = SparkDays) =>
            prices.OrderBy(p => p.Key, StringComparer.Ordinal).Where(p => p.Value.ContainsKey(key)).Select(p => p.Value[key])
                  .Reverse().Take(days).Reverse().ToList();

        /// <summary>Median of the values; 0 when empty.</summary>
        public static double Median(IList<long> xs)
        {
            if (xs.Count == 0) return 0;
            var s = xs.OrderBy(x => x).ToList();
            return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2.0;
        }

        /// <summary>True when the last price is at least 10% under the median of the ones before it (at least <see cref="MinDays"/> of them).</summary>
        public static bool Cheap(IList<long> series)
        {
            if (series.Count <= MinDays) return false;
            var before = series.Take(series.Count - 1).ToList();
            return series[series.Count - 1] <= CheapRatio * Median(before);
        }

        /// <summary>Tooltip text: today's buy-order price against the lowest, usual (median) and highest of the series.</summary>
        public static string Tip(IList<long> series)
        {
            if (series.Count < 2) return "Price history starts today: one buy-order price is kept per day.";
            return "Buy-order price, last " + series.Count + " days: lowest " + Coin(series.Min()) + ", usual " + Coin((long)Median(series))
                + ", highest " + Coin(series.Max()) + ". Today " + Coin(series[series.Count - 1]) + "."
                + (Cheap(series) ? "\nCheaper than usual: a good day to buy." : "");
        }

        /// <summary>Copper as "1g 52s 3c", dropping leading zero parts.</summary>
        public static string Coin(long c)
        {
            var g = c / 10000; var s = c / 100 % 100; var k = c % 100;
            return g > 0 ? g + "g " + s + "s " + k + "c" : s > 0 ? s + "s " + k + "c" : k + "c";
        }
    }
}
