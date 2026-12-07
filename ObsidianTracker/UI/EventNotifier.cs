using System;
using System.Collections.Generic;
using Blish_HUD;
using Blish_HUD.Controls;
using ObsidianTracker.Core;

namespace ObsidianTracker.UI
{
    /// <summary>
    /// On-screen notices for Today tasks with Notification ON: one 5 minutes before each start, one when it starts.
    /// Runs once a second from the module's Update, whether the window is open or not; each notice is shown once.
    /// </summary>
    internal sealed class EventNotifier
    {
        private static readonly TimeSpan Ahead = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan StartGrace = TimeSpan.FromMinutes(1);
        private const int ShowSeconds = 6;

        // "task|run|start time|kind" of notices already shown (or due while not in game).
        private readonly HashSet<string> _shown = new HashSet<string>();

        public void Tick(IEnumerable<TodayTask> tasks, Func<string, bool> isOn, DateTime nowUtc)
        {
            if (tasks == null) return;
            if (_shown.Count > 1000) _shown.Clear();
            foreach (var t in tasks)
            {
                if (t.Schedule == null || t.Schedule.Count == 0 || !isOn(t.Id)) continue;
                foreach (var r in Today.Runs(t, nowUtc))
                {
                    var name = t.Task + (r.Name != "" && r.Name != t.Task ? " - " + r.Name : "");
                    if (nowUtc - r.LastStartUtc < StartGrace)
                        Show(t.Id + "|" + r.Name + "|" + r.LastStartUtc.Ticks + "|now", name + " is starting now");
                    var left = r.NextStartUtc - nowUtc;
                    if (left > TimeSpan.Zero && left <= Ahead)
                        Show(t.Id + "|" + r.Name + "|" + r.NextStartUtc.Ticks + "|soon", name + " starts in " + (int)Math.Ceiling(left.TotalMinutes) + " min");
                }
            }
        }

        private void Show(string key, string text)
        {
            if (!_shown.Add(key)) return;
            // Only while playing; a notice due on the character select or loading screen is dropped, not queued.
            if (!GameService.GameIntegration.Gw2Instance.IsInGame) return;
            ScreenNotification.ShowNotification(text, ScreenNotification.NotificationType.Info, null, ShowSeconds);
        }
    }
}
