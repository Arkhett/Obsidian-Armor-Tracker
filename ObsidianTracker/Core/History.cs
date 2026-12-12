// Daily account snapshots per armor weight and the progress figures the History tab derives from them.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// One reset day's account picture for one armor weight: the last update of that day.
    /// Today's snapshot is replaced on every update until the daily reset.
    /// </summary>
    public class DaySnapshot
    {
        /// <summary>UTC reset day "yyyy-MM-dd".</summary>
        public string Day;
        /// <summary>Armor weight the snapshot is for.</summary>
        public string Weight;
        /// <summary>Unix time in milliseconds of the update.</summary>
        public long T;
        /// <summary>Progress towards the full set, 0..1 (see <c>History.SetProgress</c>).</summary>
        public double SetPct;
        /// <summary>Number of pieces crafted.</summary>
        public int Crafted;
        /// <summary>Gold in the wallet at the update.</summary>
        public double Gold;
        /// <summary>Piece slot -> progress 0..1.</summary>
        public Dictionary<string, double> Pieces = new Dictionary<string, double>();
        /// <summary>Material key -> how many the account had.</summary>
        public Dictionary<string, long> V = new Dictionary<string, long>();
    }

    /// <summary>Per-day snapshots for the History tab.</summary>
    public static class History
    {
        /// <summary>
        /// Progress towards the full set: the average of the pieces' progress, omitted pieces left out. A crafted piece counts 100 %;
        /// any other piece counts the share of its recipe parts the account holds, materials assigned as on Pieces ("farm first" piece, then craft order).
        /// </summary>
        public static double SetProgress(IList<PieceRow> pieces)
        {
            var counted = pieces.Where(p => !p.Omitted).ToList();
            return counted.Count == 0 ? 0 : counted.Sum(p => p.Crafted ? 1 : Math.Min(1, p.Pct)) / counted.Count;
        }

        /// <summary>A stored day's set progress with the pieces in <paramref name="omitted"/> left out (the stored figure when none is).</summary>
        public static double SetProgress(DaySnapshot s, ICollection<string> omitted)
        {
            if (omitted.Count == 0 || s.Pieces.Count == 0) return s.SetPct;
            var counted = s.Pieces.Where(kv => !omitted.Contains(kv.Key)).Select(kv => kv.Value).ToList();
            return counted.Count == 0 ? 0 : counted.Average();
        }

        /// <summary>Builds today's snapshot from the tracker model.</summary>
        public static DaySnapshot Snapshot(TrackerModel M)
        {
            var pieces = Views.Pieces(M);
            var d = new DaySnapshot
            {
                Day = M.Day, Weight = M.Req.Weight, T = Time.ToUnixMs(M.NowUtc), SetPct = SetProgress(pieces),
                Crafted = M.Crafted.Count, Gold = Text.Gold(M.Acc.Wallet.Get(1)),
            };
            foreach (var p in pieces) d.Pieces[p.Piece.Slot] = p.Crafted ? 1 : Math.Min(1, p.Pct);
            foreach (var m in M.Mats) d.V[m.Key] = m.Have;
            return d;
        }

        /// <summary>
        /// "Farm only this piece": the piece's progress on day <paramref name="s"/>, from that day's counts with the piece taking
        /// materials first (as on Pieces). A piece stored as done stays 100 %. Older days use today's recipe and collections.
        /// </summary>
        public static double PiecePct(TrackerModel M, Piece piece, DaySnapshot s)
        {
            if (s.Pieces.TryGetValue(piece.Slot, out var stored) && stored >= 1) return 1;
            var parts = Tracker.PieceParts(M.Req, piece, M.CollectionDone);
            if (parts.Count == 0) return 1;
            var pool = new Dictionary<string, long>(s.V);
            double sum = 0;
            foreach (var part in parts)
            {
                var have = Math.Min(part.Qty, Math.Max(0, pool.Get(part.Key)));
                pool[part.Key] = pool.Get(part.Key) - have;
                sum += part.Qty != 0 ? (double)have / part.Qty : 1;
            }
            return sum / parts.Count;
        }

        /// <summary>The weight's snapshots, newest day first.</summary>
        public static List<DaySnapshot> Days(IEnumerable<DaySnapshot> all, string weight) =>
            all.Where(d => d.Weight == weight).OrderByDescending(d => d.Day, StringComparer.Ordinal).ToList();

        /// <summary>The latest snapshot of a day before <paramref name="day"/> (the last day the player updated), or null.</summary>
        public static DaySnapshot Before(IEnumerable<DaySnapshot> newestFirst, string day) =>
            newestFirst.FirstOrDefault(d => string.CompareOrdinal(d.Day, day) < 0);

        /// <summary>"yyyy-MM-dd" of the reset day before <paramref name="day"/>.</summary>
        public static string PreviousDay(string day) =>
            DateTime.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// <summary>A reset day as "Mon 07 Dec 2026".</summary>
        public static string DayLabel(string day, bool year = true) =>
            DateTime.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString(year ? "ddd dd MMM yyyy" : "ddd dd MMM", CultureInfo.InvariantCulture);

        /// <summary>A change of a 0..1 share in percentage points: "+1.2 %", "-0.4 %", "0 %".</summary>
        public static string Delta(double d)
        {
            var p = Math.Round(d * 1000) / 10;
            if (p == 0) return "0 %";
            return (p > 0 ? "+" : "") + p.ToString("0.0", CultureInfo.InvariantCulture) + " %";
        }

        /// <summary>A 0..1 share as a percentage with one decimal: "12.3 %".</summary>
        public static string Pct(double x) => (Math.Round(x * 1000) / 10).ToString("0.0", CultureInfo.InvariantCulture) + " %";
    }
}
