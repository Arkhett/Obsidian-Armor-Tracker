using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using ObsidianTracker.Core;

namespace ObsidianTracker.UI
{
    /// <summary>
    /// The Today tab: Daily and Weekly tasks as cards with a status pill, live next-start countdown coloured by how close it is
    /// (green = on now, amber = within 30 min), a Notification ON/OFF toggle on timed tasks, waypoint to chat and Done/Skip ticks.
    /// Built on the UI thread from a finished <see cref="TrackerModel"/>; <see cref="Tick"/> only rewrites the countdowns.
    /// Each cell shows the short form; the long text (full status, reward, where/how) is in the tooltips.
    /// </summary>
    internal sealed class TodayView
    {
        private const int BtnW = 62, BtnGap = 6, ColGap = 14, ScrollW = 24, Inner = 8;

        private readonly FlowPanel _root;
        private readonly FlowPanel _summary;
        private readonly Label _message;
        private readonly FlowPanel _list;
        private readonly Action<string, string> _onTick;
        private readonly Func<string, bool> _notifyOn;
        private readonly Action<string, bool> _onNotify;
        private readonly List<(TodayTask Task, Label Next)> _countdowns = new List<(TodayTask, Label)>();
        private readonly int _rowW, _statusW, _taskW, _nextW, _btnPanelW;
        private Badge _daily, _weekly, _nowBadge;
        private TrackerModel _model;
        private List<TodayRow> _rows = new List<TodayRow>();

        /// <param name="onTick">Called with (task id, "Done" / "Skip" / null to clear) when a tick button is pressed.</param>
        /// <param name="notifyOn">Whether a task's notifications are on.</param>
        /// <param name="onNotify">Called with (task id, new value) when a Notification toggle is pressed.</param>
        public TodayView(Container parent, Action<string, string> onTick, Func<string, bool> notifyOn, Action<string, bool> onNotify)
        {
            _onTick = onTick;
            _notifyOn = notifyOn;
            _onNotify = onNotify;
            _root = new FlowPanel
            {
                Parent = parent,
                Size = parent.ContentRegion.Size,
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
                ControlPadding = new Vector2(0, 8),
            };
            _summary = new FlowPanel { Parent = _root, Width = _root.Width - ScrollW, Height = 22, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(8, 0) };
            _message = new Label
            {
                Parent = _root, Width = _root.Width - ScrollW, AutoSizeHeight = true, WrapText = true, Text = "",
                Font = Theme.BodyFont, TextColor = Theme.Text,
            };
            _list = new FlowPanel
            {
                Parent = _root,
                Size = new Point(_root.Width, _root.Height - 40),
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
                ControlPadding = new Vector2(0, Theme.RowGap),
                CanScroll = true,
            };

            // Columns inside a card: status | task + reward | next start | buttons (WP, Wiki, Done, Skip on one line; a task with more waypoints wraps to a second line).
            _rowW = _list.Width - ScrollW;
            _btnPanelW = 4 * BtnW + 3 * BtnGap;
            int free = _rowW - 2 * Inner - _btnPanelW - 3 * ColGap;
            _statusW = free * 20 / 100;
            _nextW = free * 28 / 100;
            _taskW = free - _statusW - _nextW;
        }

        /// <summary>Shows a message instead of the task list (no API access yet, first refresh running, ...).</summary>
        public void ShowMessage(string text)
        {
            if (_model == null) _message.Text = text;
        }

        public void Show(TrackerModel model, List<TodayRow> rows)
        {
            _model = model;
            _rows = rows;
            _message.Visible = false;
            _countdowns.Clear();
            _list.ClearChildren();
            _summary.ClearChildren();
            _daily = new Badge("", Theme.Warn) { Parent = _summary };
            _weekly = new Badge("", Theme.Warn) { Parent = _summary };
            _nowBadge = new Badge("", Theme.Good) { Parent = _summary };
            foreach (var period in new[] { "Daily", "Weekly" })
            {
                var group = Today.Sorted(rows, period).ToList();
                if (group.Count == 0) continue;
                new Heading(period, _rowW) { Parent = _list };
                foreach (var r in group) AddRow(r);
            }
            Tick(DateTime.UtcNow);
        }

        /// <summary>Pending tasks, and how many of those are on right now (for the menu badge).</summary>
        public (int Pending, int Now) Counts(DateTime nowUtc)
        {
            var pending = _rows.Where(r => r.Status == TaskStatus.Pending).ToList();
            return (pending.Count, pending.Count(r => Look.TimingOf(Today.Runs(r.Task, nowUtc)) == Timing.Now));
        }

        /// <summary>Once a second: countdowns, their colours and the summary pills from the cached model, no API calls.</summary>
        public void Tick(DateTime nowUtc)
        {
            if (_model == null) return;
            foreach (var (task, label) in _countdowns)
            {
                label.Text = Today.NextText(task, nowUtc, _model.Tz);
                label.TextColor = Theme.Of(Look.TimingOf(Today.Runs(task, nowUtc)));
            }
            int pd = _rows.Count(r => r.Task.Period == "Daily" && r.Status == TaskStatus.Pending);
            int pw = _rows.Count(r => r.Task.Period == "Weekly" && r.Status == TaskStatus.Pending);
            SetPill(_daily, pd == 0 ? "Daily: all done" : "Daily: " + pd + " to do", pd == 0 ? Theme.Good : Theme.Warn);
            SetPill(_weekly, pw == 0 ? "Weekly: all done" : "Weekly: " + pw + " to do", pw == 0 ? Theme.Good : Theme.Warn);
            var now = Counts(nowUtc).Now;
            SetPill(_nowBadge, now + " on now", Theme.Good);
            _nowBadge.Visible = now > 0;
        }

        private static void SetPill(Badge b, string text, Color c)
        {
            if (b.Text != text) b.Text = text;
            b.Color = c;
        }

        private static Color ColorOf(TaskStatus s)
        {
            switch (s)
            {
                case TaskStatus.Done: return Theme.Good;
                case TaskStatus.Pending: return Theme.Warn;
                case TaskStatus.NotNeeded: return Theme.Muted;
                default: return new Color(255, 150, 80);
            }
        }

        private void AddRow(TodayRow r)
        {
            var t = r.Task;
            var color = ColorOf(r.Status);
            var done = r.Status == TaskStatus.Done || r.Status == TaskStatus.NotNeeded;
            var card = new Card
            {
                Parent = _list, Width = _rowW, HeightSizingMode = SizingMode.AutoSize, Stripe = color,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(Inner, 6),
            };
            var line = new FlowPanel
            {
                Parent = card, Width = _rowW - 2 * Inner, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(ColGap, 0),
            };

            var status = Column(line, _statusW);
            new Badge(r.StatusLabel, color) { Parent = status, BasicTooltipText = r.Detail != "" ? r.Detail : null };
            var d = ShortDetail(r);
            if (d != "") new Label { Parent = status, Width = _statusW, AutoSizeHeight = true, WrapText = true, Text = d, Font = Theme.TinyFont, TextColor = Theme.Muted, BasicTooltipText = r.Detail };

            var task = Column(line, _taskW);
            var tip = Join(t.Get, t.Where, t.How, t.Takes != null ? "Takes " + t.Takes : null);
            new Label { Parent = task, Width = _taskW, AutoSizeHeight = true, WrapText = true, Text = t.Task, Font = Theme.BodyFont, TextColor = done ? Theme.Muted : Theme.TitleC, BasicTooltipText = tip };
            var reward = RewardText(t);
            if (reward != "")
                new Label { Parent = task, Width = _taskW, AutoSizeHeight = true, WrapText = true, Text = reward, Font = Theme.SmallFont, TextColor = done ? Theme.Muted : Theme.Accent, BasicTooltipText = tip };

            var nextCol = Column(line, _nextW);
            var next = new Label { Parent = nextCol, Width = _nextW, AutoSizeHeight = true, WrapText = true, Text = "", Font = Theme.BodyFont };
            _countdowns.Add((t, next));
            if (t.Schedule != null && t.Schedule.Count > 0) AddNotifyToggle(nextCol, t);

            var buttons = new FlowPanel
            {
                Parent = line, Width = _btnPanelW, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(BtnGap, 4),
            };
            AddWp(buttons, t.Wp, t.WpName);
            AddWp(buttons, t.Wp2, t.Wp2Name);
            AddWp(buttons, t.Wp3, t.Wp3Name);
            if (!string.IsNullOrEmpty(t.Link)) Button(buttons, "Wiki", t.Link, () => OpenLink(t.Link));

            var tick = _model.Ticks != null && _model.Ticks.TryGetValue(t.Id, out var v) ? v : null;
            Button(buttons, tick == "Done" ? "Undo" : "Done", "Mark done for this reset", () => _onTick(t.Id, tick == "Done" ? null : "Done"), tick == "Done" ? null : Theme.CheckIcon);
            Button(buttons, tick == "Skip" ? "Undo" : "Skip", "Not doing it this reset", () => _onTick(t.Id, tick == "Skip" ? null : "Skip"));

            foreach (var s in r.Subs)
            {
                var sub = new FlowPanel
                {
                    Parent = card, Width = _rowW - 2 * Inner, HeightSizingMode = SizingMode.AutoSize,
                    FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0),
                };
                new Panel { Parent = sub, Width = _statusW + ColGap - 6 - 22, Height = 1 };
                new Image { Parent = sub, Size = new Point(16, 16), Texture = s.Done ? Theme.CheckIcon : Theme.CrossIcon, Tint = s.Done ? Color.White : Color.White * 0.45f };
                new Label
                {
                    Parent = sub, Width = _taskW + _nextW, AutoSizeHeight = true, WrapText = true, Font = Theme.SmallFont,
                    Text = s.Title + (string.IsNullOrEmpty(s.Progress) ? "" : "   " + s.Progress),
                    TextColor = s.Done ? Theme.Muted : Theme.Text,
                };
            }
        }

        /// <summary>"Notification" + ON/OFF under the countdown of a timed task; ON shows an on-screen notice 5 min before each start and at the start.</summary>
        private void AddNotifyToggle(Container parent, TodayTask t)
        {
            var on = _notifyOn(t.Id);
            var row = new FlowPanel
            {
                Parent = parent, Width = _nextW, Height = 30,
                FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0),
            };
            new Label { Parent = row, Text = "Notification", AutoSizeWidth = true, Height = 30, VerticalAlignment = VerticalAlignment.Middle, Font = Theme.SmallFont, TextColor = Theme.Muted };
            var b = new StandardButton
            {
                Parent = row, Text = on ? "ON" : "OFF", Width = 56,
                BasicTooltipText = "On-screen notice 5 minutes before " + t.Task + " starts, and again when it starts",
            };
            b.Click += (s, e) => _onNotify(t.Id, !on);
        }

        private static FlowPanel Column(Container parent, int width) => new FlowPanel
        {
            Parent = parent, Width = width, HeightSizingMode = SizingMode.AutoSize,
            FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 3),
        };

        /// <summary>What to take from the reward: the Hero's Choice pick when there is one, else the short reward line.</summary>
        private static string RewardText(TodayTask t)
        {
            if (!string.IsNullOrEmpty(t.Auto?.Pick)) return "Pick: " + t.Auto.Pick;
            return t.Reward ?? t.Get ?? "";
        }

        /// <summary>The status detail cut to a few words; the full text stays in the tooltip.</summary>
        private static string ShortDetail(TodayRow r)
        {
            if (r.Detail.StartsWith("chest claimed - but no", StringComparison.Ordinal)) return "not picked yet: open the chest";
            return r.Detail.Length <= 40 ? r.Detail : r.Detail.Substring(0, 37) + "...";
        }

        /// <summary>
        /// WP: copies the chat code and pastes it when the chat box is already open (see <see cref="ItemUi.ToChat"/>).
        /// GW2 only opens the map on a waypoint when its link is clicked in a sent message, so the user sends it with Enter.
        /// </summary>
        internal static void AddWp(Container parent, string code, string name)
        {
            if (string.IsNullOrEmpty(code)) return;
            Button(parent, "WP", (name ?? "Waypoint") + "\n" + code + "\nCopies the waypoint (pastes it if the chat is open): send it, then click the link to open the map",
                () => ItemUi.ToChat(code, name ?? "waypoint"));
        }

        private static void Button(Container parent, string text, string tooltip, Action onClick, Blish_HUD.Content.AsyncTexture2D icon = null)
        {
            var b = new StandardButton { Parent = parent, Text = text, Width = BtnW, BasicTooltipText = tooltip };
            if (icon != null) { b.Icon = icon; b.ResizeIcon = true; }
            b.Click += (s, e) => onClick();
        }

        internal static void OpenLink(string url)
        {
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
            try { Process.Start(url); } catch (Exception) { ScreenNotification.ShowNotification("Could not open the link"); }
        }

        private static string Join(params string[] parts) => string.Join("\n", parts.Where(p => !string.IsNullOrEmpty(p)));

        public void Dispose() => _root.Dispose();
    }
}
