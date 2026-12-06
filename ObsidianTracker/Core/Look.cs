using System.Collections.Generic;
using System.Linq;

namespace ObsidianTracker.Core
{
    /// <summary>How close a scheduled task is: running now, starting soon, later, or not scheduled.</summary>
    public enum Timing { None, Later, Soon, Now }

    /// <summary>Pure display decisions the UI colours by (no Blish refs, so they are unit-tested).</summary>
    public static class Look
    {
        public const int SoonMinutes = 30;

        /// <summary>Now when any run is on, Soon when the next start is within 30 min, else Later; None without a schedule.</summary>
        public static Timing TimingOf(IEnumerable<Run> runs)
        {
            var list = runs?.ToList() ?? new List<Run>();
            if (list.Count == 0) return Timing.None;
            if (list.Any(r => r.IsNow)) return Timing.Now;
            return list.Min(r => r.MinutesToNext) <= SoonMinutes ? Timing.Soon : Timing.Later;
        }

        /// <summary>Copper split into gold, silver and copper coins (negative values count as 0).</summary>
        public static (long Gold, long Silver, long Copper) Coins(long copper)
        {
            if (copper < 0) copper = 0;
            return (copper / 10000, copper / 100 % 100, copper % 100);
        }
    }
}
