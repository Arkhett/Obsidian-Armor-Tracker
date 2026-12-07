using System;
using System.Collections.Generic;
using System.Linq;

namespace ObsidianTracker.Core
{
    /// <summary>
    /// What the module remembers between refreshes (state.json): the counts at the first refresh after daily reset,
    /// a refresh history for pace estimates, one snapshot per day for the History tab, and manual Done/Skip ticks.
    /// </summary>
    public class TrackerState
    {
        public const int MaxHistory = 500;

        /// <summary>UTC day "yyyy-MM-dd" -> that day's baseline; only the current day is kept.</summary>
        public Dictionary<string, DayState> Days = new Dictionary<string, DayState>();
        public List<HistoryEntry> History = new List<HistoryEntry>();
        /// <summary>One snapshot per reset day and armor weight (History tab); at most <see cref="MaxDays"/> per weight.</summary>
        public List<DaySnapshot> Daily = new List<DaySnapshot>();
        public const int MaxDays = 366;
        /// <summary>Task id -> "Done" or "Skip", valid only for <see cref="TicksDay"/>.</summary>
        public Dictionary<string, string> Ticks = new Dictionary<string, string>();
        public string TicksDay;
        /// <summary>Today task ids with notifications on; kept across resets.</summary>
        public HashSet<string> Notify = new HashSet<string>();

        public void SetNotify(string taskId, bool on)
        {
            if (on) Notify.Add(taskId); else Notify.Remove(taskId);
        }

        /// <summary>Ticks that still apply on <paramref name="day"/>; ticks from an earlier day are dropped at reset.</summary>
        public IDictionary<string, string> TicksFor(string day) =>
            TicksDay == day ? Ticks : new Dictionary<string, string>();

        public void SetTick(string day, string taskId, string value)
        {
            if (TicksDay != day) { Ticks = new Dictionary<string, string>(); TicksDay = day; }
            if (string.IsNullOrEmpty(value)) Ticks.Remove(taskId); else Ticks[taskId] = value;
        }

        /// <summary>
        /// Starts a new day's baseline on the first refresh after reset, and appends this refresh to the history.
        /// </summary>
        public void Record(string day, IDictionary<string, long> snapshot, IEnumerable<MaterialRow> mats, double gold, DateTime nowUtc)
        {
            if (!Days.ContainsKey(day)) Days = new Dictionary<string, DayState> { [day] = new DayState { Baseline = new Dictionary<string, long>(snapshot) } };
            var v = new Dictionary<string, long>();
            foreach (var m in mats) v[m.Key] = m.Have;
            History.Add(new HistoryEntry { T = Time.ToUnixMs(nowUtc), V = v, Gold = gold });
            if (History.Count > MaxHistory) History = History.Skip(History.Count - MaxHistory).ToList();
        }

        /// <summary>
        /// Puts the snapshot in place of that day's earlier one (same weight), so each day keeps its last update.
        /// A replaced snapshot is never changed, only swapped: lists handed to the UI stay valid.
        /// </summary>
        public void RecordDay(DaySnapshot snap)
        {
            var list = Daily.Where(d => !(d.Day == snap.Day && d.Weight == snap.Weight)).ToList();
            list.Add(snap);
            var old = list.Where(d => d.Weight == snap.Weight).OrderByDescending(d => d.Day, StringComparer.Ordinal).Skip(MaxDays).ToList();
            Daily = list.Except(old).ToList();
        }

        public IDictionary<string, long> BaselineFor(string day) =>
            Days.TryGetValue(day, out var d) && d.Baseline != null ? d.Baseline : new Dictionary<string, long>();
    }

    public class DayState { public Dictionary<string, long> Baseline = new Dictionary<string, long>(); }

    public class HistoryEntry
    {
        /// <summary>Unix time in milliseconds.</summary>
        public long T;
        public Dictionary<string, long> V = new Dictionary<string, long>();
        public double Gold;
    }
}
