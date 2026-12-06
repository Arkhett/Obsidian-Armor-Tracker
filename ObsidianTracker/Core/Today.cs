using System;
using System.Collections.Generic;
using System.Linq;

namespace ObsidianTracker.Core
{
    public enum TaskStatus { Pending = 0, Check = 1, Done = 3, NotNeeded = 4 }

    /// <summary>One start of a scheduled event: either running now, or the next start.</summary>
    public class Run
    {
        public string Name;
        public DateTime LastStartUtc, NextStartUtc;
        public bool IsNow;
        public long MinutesSinceStart, MinutesToNext;
    }

    public class SubRow { public string Title, Progress; public bool Done; }

    /// <summary>A row of the Today tab.</summary>
    public class TodayRow
    {
        public TodayTask Task;
        public TaskStatus Status;
        public string Detail = "";
        public MaterialRow Mat;
        /// <summary>Weekly achievements under the task, open ones first.</summary>
        public List<SubRow> Subs = new List<SubRow>();

        public string StatusLabel => Today.Label(Status);
        public string StatusText => StatusLabel + (Detail != "" ? "\n" + Detail : "");
    }

    /// <summary>The Today tab: daily and weekly tasks with status and next start.</summary>
    public static class Today
    {
        public static string Label(TaskStatus s)
        {
            switch (s)
            {
                case TaskStatus.Pending: return "PENDING";
                case TaskStatus.Done: return "DONE";
                case TaskStatus.NotNeeded: return "NOT NEEDED";
                default: return "CHECK";
            }
        }

        /// <summary>All rows in data order; sort with <see cref="Sorted"/> for display.</summary>
        public static List<TodayRow> Rows(TrackerModel M) => M.Req.Today.Select(t => Row(M, t)).ToList();

        /// <summary>Rows of one period ("Daily" / "Weekly"), open tasks first.</summary>
        public static IEnumerable<TodayRow> Sorted(IEnumerable<TodayRow> rows, string period) =>
            rows.Where(r => r.Task.Period == period).OrderBy(r => (int)r.Status);

        public static TodayRow Row(TrackerModel M, TodayTask t)
        {
            var row = new TodayRow { Task = t, Mat = M.ByKey.Get(t.Mat ?? "") };
            (row.Status, row.Detail) = StatusOf(M, t, row.Mat);
            var a = t.Auto;
            if (a?.Type == "weekly")
                foreach (var w in M.Weekly.Where(w => Matches(w, a))) row.Subs.Add(new SubRow { Title = w.Name, Progress = w.Progress, Done = w.Done });
            row.Subs = row.Subs.OrderBy(s => s.Done ? 1 : 0).ToList();
            return row;
        }

        private static bool Matches(AchRow w, TaskAuto a) => a.Match.Any(s => Text.Lower(w.Category).Contains(s));

        /// <summary>Order: manual tick, goal reached, then what the API shows for the task type.</summary>
        public static (TaskStatus, string) StatusOf(TrackerModel M, TodayTask t, MaterialRow m)
        {
            var a = t.Auto ?? new TaskAuto();
            var manual = M.Ticks.Get(t.Id);
            if (!string.IsNullOrEmpty(manual)) return (manual == "Done" ? TaskStatus.Done : TaskStatus.NotNeeded, "marked " + manual);
            if (m != null && m.Left <= 0 && t.Period == "Daily" && t.Id != "d_conv") return (TaskStatus.NotNeeded, "goal reached");
            bool? chest = null;
            if (!string.IsNullOrEmpty(a.Mapchest)) chest = M.Acc.MapChests.Any(c => c.StartsWith(a.Mapchest, StringComparison.Ordinal));
            if (a.Type == "mapchest") return chest == true ? (TaskStatus.Done, "daily chest claimed") : (TaskStatus.Pending, "");
            if (a.Type == "gain")
            {
                var k = a.Kind + ":" + a.Id;
                var cur = M.Snapshot.Get(k);
                var baseline = M.State.BaselineFor(M.Day);
                var gn = cur - (baseline.TryGetValue(k, out var b) ? b : cur);
                var min = a.Min is long mn && mn != 0 ? mn : 1;
                if (chest == true && gn < min)
                    return (TaskStatus.Done, "chest claimed - but no " + (a.Pick ?? "item") + " yet: if the chest is still in your bags, open it and pick it");
                if (chest == true) return (TaskStatus.Done, "chest claimed, +" + gn + " " + (a.Pick ?? ""));
                if (gn >= min) return (TaskStatus.Done, "+" + gn + " since reset");
                return (TaskStatus.Pending, gn > 0 ? "+" + gn + " since reset" : "");
            }
            if (a.Type == "gifts")
            {
                long left = 0, need = 0;
                foreach (var q in M.Req.MapGifts) { left += M.ByKey[q.Key].Left; need += M.ByKey[q.Key].Need; }
                return left <= 0 ? (TaskStatus.Done, "all gifts collected") : (TaskStatus.Pending, (need - left) + " / " + need + " gifts");
            }
            if (a.Type == "weekly")
            {
                var rows = M.Weekly.Where(w => Matches(w, a)).ToList();
                if (rows.Count == 0) return (TaskStatus.Check, "no data");
                var open = rows.Count(w => !w.Done);
                return (open > 0 ? TaskStatus.Pending : TaskStatus.Done, (rows.Count - open) + " of " + rows.Count + " done");
            }
            return (TaskStatus.Check, "");
        }

        /// <summary>Current or next start of each scheduled event of a task; empty for "any time" tasks.</summary>
        public static List<Run> Runs(TodayTask t, DateTime nowUtc)
        {
            var output = new List<Run>();
            var nowMs = Time.ToUnixMs(nowUtc);
            var dayStart = Time.ToUnixMs(Time.DayStart(nowUtc));
            foreach (var s in t.Schedule ?? new List<ScheduleEntry>())
            {
                var hm = s.Start.Split(':');
                long first = dayStart - 86400000L + long.Parse(hm[0]) * 3600000L + long.Parse(hm[1]) * 60000L, step = s.Every * 60000L;
                var k = (long)Math.Floor((double)(nowMs - first) / step);
                long last = first + k * step, nxt = last + step;
                var since = (long)Math.Floor((nowMs - last) / 60000.0);
                output.Add(new Run
                {
                    Name = s.Name ?? "", LastStartUtc = Time.FromUnixMs(last), NextStartUtc = Time.FromUnixMs(nxt),
                    IsNow = since < s.Window, MinutesSinceStart = since,
                    MinutesToNext = (long)Math.Floor((nxt - nowMs) / 60000.0) + 1
                });
            }
            return output;
        }

        /// <summary>The "Next start" cell: "NOW (started 5 min ago)" or "20:00  (in 21 min)", or the time note, plus how long it takes.</summary>
        public static string NextText(TodayTask t, DateTime nowUtc, TimeZoneInfo tz)
        {
            var lines = Runs(t, nowUtc).Select(r => (r.Name != "" ? r.Name + ": " : "") + (r.IsNow
                ? "NOW (started " + r.MinutesSinceStart + " min ago)"
                : Time.Local(r.NextStartUtc, tz, "HH:mm") + "  (in " + Text.InMinutes(r.MinutesToNext) + ")")).ToList();
            var txt = lines.Count > 0 ? string.Join("\n", lines) : (t.TimeNote ?? "");
            if (!string.IsNullOrEmpty(t.Takes)) txt += "\n- Takes " + t.Takes;
            return txt;
        }

        /// <summary>Summary line: pending counts and time to each reset.</summary>
        public static string Header(IEnumerable<TodayRow> rows, DateTime nowUtc, TimeZoneInfo tz)
        {
            var list = rows.ToList();
            int pd = list.Count(r => r.Task.Period == "Daily" && r.Status == TaskStatus.Pending);
            int pw = list.Count(r => r.Task.Period == "Weekly" && r.Status == TaskStatus.Pending);
            return "Daily: " + pd + " pending  (reset in " + Text.Until((Time.NextDailyReset(nowUtc) - nowUtc).TotalMilliseconds) + ")      Weekly: " + pw +
                " pending  (reset in " + Text.Until((Time.NextWeeklyReset(nowUtc) - nowUtc).TotalMilliseconds) + ")      Refreshed " + Time.Local(nowUtc, tz, "ddd dd MMM HH:mm");
        }
    }
}
