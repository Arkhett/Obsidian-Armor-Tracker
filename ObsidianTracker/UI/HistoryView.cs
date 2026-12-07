using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using ObsidianTracker.Core;

namespace ObsidianTracker.UI
{
    /// <summary>
    /// The History tab: one entry per reset day the player updated (today's changes live with every update),
    /// days listed on the left, the picked day on the right: set progress, pieces, wallet and every material
    /// with its change since the day before, filtered by group like the Materials tab. The top line shows the set progress gained since yesterday.
    /// </summary>
    internal sealed class HistoryView
    {
        private const int ListW = 200;
        private const string SetTip =
            "Progress towards the full set: the average of the six pieces. A crafted piece counts 100 %; any other piece counts " +
            "the share of its recipe parts you hold, with materials given to the pieces in craft order (as on the Pieces tab).";

        private const string NeedTip =
            "How many the pieces you have not crafted yet need in total, not what is left after what you hold. " +
            "Always today's figure, also on older days.";

        private readonly Panel _root;
        private readonly Label _intro, _since;
        private readonly FlowPanel _days, _detail;
        private readonly int _w;
        private TrackerModel _model;
        // Picked day; null = today, so the live entry stays picked across updates and resets.
        private string _day;
        private string _group = "All";

        public HistoryView(Container parent)
        {
            _root = new Panel { Parent = parent, Size = parent.ContentRegion.Size };
            var w = _root.Width - Ui.ScrollW;
            _intro = new Label
            {
                Parent = _root, Location = new Point(0, 0), Width = w / 2, Height = 26, Font = Theme.SmallFont, TextColor = Theme.Muted,
                Text = "One entry per reset day you updated; today changes live.", VerticalAlignment = VerticalAlignment.Middle,
            };
            _since = new Label
            {
                Parent = _root, Location = new Point(w / 2, 0), Width = w - w / 2, Height = 26, Font = Theme.BodyFont, TextColor = Theme.Text,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Middle, Text = "", BasicTooltipText = SetTip,
            };
            var top = 34;
            _days = new FlowPanel
            {
                Parent = _root, Location = new Point(0, top), Size = new Point(ListW, _root.Height - top),
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), CanScroll = true,
            };
            _detail = new FlowPanel
            {
                Parent = _root, Location = new Point(ListW + 12, top), Size = new Point(_root.Width - ListW - 12, _root.Height - top),
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, Theme.RowGap), CanScroll = true,
            };
            _w = _detail.Width - Ui.ScrollW;
        }

        public void Show(TrackerModel model)
        {
            _model = model;
            if (_day != null && !model.Days.Any(d => d.Day == _day)) _day = null;
            Redraw();
        }

        private void Pick(string day)
        {
            _day = day == _model?.Day ? null : day;
            Redraw();
        }

        private void Redraw()
        {
            var M = _model;
            if (M == null || M.Days.Count == 0) return;
            var days = M.Days;
            var today = days[0];

            // "Progress towards full set since yesterday: +1.2 %" (or since the last day updated, when that was earlier)
            var prev = History.Before(days, M.Day);
            if (prev == null)
            {
                _since.Text = "Progress towards full set since yesterday: no earlier day yet";
                _since.TextColor = Theme.Muted;
            }
            else
            {
                var d = today.SetPct - prev.SetPct;
                var when = prev.Day == History.PreviousDay(M.Day) ? "yesterday" : History.DayLabel(prev.Day, false);
                _since.Text = "Progress towards full set since " + when + ": " + History.Delta(d);
                _since.TextColor = d > 0.0005 ? Theme.Good : (d < -0.0005 ? Theme.Bad : Theme.Text);
            }

            // day list: today first, then older days
            var picked = days.FirstOrDefault(x => x.Day == (_day ?? M.Day)) ?? today;
            _days.ClearChildren();
            foreach (var s in days)
            {
                var before = History.Before(days, s.Day);
                var label = s.Day == M.Day ? "Today (live)" : History.DayLabel(s.Day, false);
                var b = new StandardButton
                {
                    Parent = _days, Width = ListW - Ui.ScrollW, Text = label, Enabled = s != picked,
                    BasicTooltipText = History.DayLabel(s.Day) + "\nSet " + History.Pct(s.SetPct) +
                                       (before != null ? " (" + History.Delta(s.SetPct - before.SetPct) + ")" : ""),
                };
                var day = s.Day;
                b.Click += (o, e) => Pick(day);
            }
            ShowDay(picked, History.Before(days, picked.Day));
        }

        private void ShowDay(DaySnapshot s, DaySnapshot prev)
        {
            var M = _model;
            _detail.ClearChildren();
            var isToday = s.Day == M.Day;
            var at = DateTimeOffset.FromUnixTimeMilliseconds(s.T).UtcDateTime;
            Ui.Title(_detail, (isToday ? "Today" : History.DayLabel(s.Day)) + "  -  " + (isToday ? "updated " : "last update ") + Time.Local(at, M.Tz, "HH:mm"), _w);
            var vs = prev == null ? "" : (prev.Day == History.PreviousDay(s.Day) ? "the day before" : History.DayLabel(prev.Day, false));

            // summary: set bar, change, pieces crafted, wallet
            var sum = new FlowPanel
            {
                Parent = _detail, Width = _w, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(10, 6),
            };
            Piece(sum, "Full set:").BasicTooltipText = SetTip;
            new Bar(s.SetPct, s.SetPct >= 1 ? Theme.Good : Theme.Accent, History.Pct(s.SetPct)) { Parent = sum, Width = 260, BasicTooltipText = SetTip };
            if (prev != null)
            {
                var d = s.SetPct - prev.SetPct;
                new Badge(History.Delta(d) + " vs " + vs, d > 0.0005 ? Theme.Good : (d < -0.0005 ? Theme.Bad : Theme.Muted)) { Parent = sum };
            }
            new Badge(s.Crafted + " / " + Math.Max(6, s.Pieces.Count) + " crafted", s.Crafted > 0 ? Theme.Good : Theme.Muted) { Parent = sum };
            Piece(sum, "   Wallet:");
            Ui.Coins(sum, (long)Math.Round(s.Gold * 10000), big: true);

            // pieces: slot and progress
            var pieces = new FlowPanel
            {
                Parent = _detail, Width = _w, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(8, 6),
            };
            var pw = (_w - 5 * 8) / 6;
            foreach (var p in M.Req.Pieces)
            {
                if (!s.Pieces.TryGetValue(p.Slot, out var pct)) continue;
                var label = p.Slot + " " + (pct >= 1 ? "done" : History.Pct(pct));
                new Bar(pct, pct >= 1 ? Theme.Good : Theme.Warn, label) { Parent = pieces, Width = pw };
            }

            // group filter, as on the Materials tab without Craft
            var bar = new FlowPanel { Parent = _detail, Width = _w, Height = 32, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0) };
            foreach (var g in MaterialsView.Groups.Where(x => x != "Craft"))
            {
                var b = new StandardButton { Parent = bar, Text = g, Width = g.Length > 6 ? 150 : 80, Enabled = g != _group };
                b.Click += (o, e) => { _group = g; Redraw(); };
            }

            // materials: changed ones first
            var rows = M.Mats.Where(m => !m.Def.InfoOnly && s.V.ContainsKey(m.Key) && (_group == "All" || m.Def.Group == _group)).Select(m =>
            {
                var have = s.V[m.Key];
                long? change = prev != null && prev.V.TryGetValue(m.Key, out var ph) ? have - ph : (long?)null;
                return (m, have, change);
            }).OrderByDescending(x => x.change.HasValue && x.change.Value != 0 ? 1 : 0).ThenByDescending(x => Math.Abs(x.change ?? 0)).ToList();

            var cols = Ui.Columns(_w - 16 - ItemUi.IconSize - Ui.ColGap, 34, 14, 16, 12);
            var head = Ui.Row(_detail, _w);
            new Panel { Parent = head, Width = 8 + ItemUi.IconSize, Height = 1 };
            var heads = new[] { "Material", "Had", prev != null ? "Change vs " + vs : "Change", "Total needed", "Had / total needed" };
            for (var i = 0; i < cols.Length; i++) Ui.SmallHead(head, cols[i], heads[i]).BasicTooltipText = i >= 3 ? NeedTip : null;
            foreach (var (m, have, change) in rows)
            {
                var row = Ui.RowCard(_detail, _w, Theme.Group(m.Def.Group));
                ItemUi.Icon(row, M, m);
                ItemUi.Name(row, cols[0], M, m);
                Ui.Cell(row, cols[1], have.ToString("N0"), Theme.TitleC);
                if (change.HasValue && change.Value != 0)
                    Ui.Cell(row, cols[2], (change.Value > 0 ? "+" : "") + change.Value.ToString("N0"), change.Value > 0 ? Theme.Good : Theme.Bad);
                else Ui.Cell(row, cols[2], change.HasValue ? "0" : "-", Theme.Muted);
                Ui.Cell(row, cols[3], m.Need.ToString("N0"), Theme.Text, NeedTip);
                var pct = m.Need > 0 ? Math.Min(1, (double)have / m.Need) : 1;
                Ui.Bar(row, cols[4] - 10, pct, pct >= 1 ? Theme.Good : Theme.Group(m.Def.Group), Ui.Count(have, m.Need));
            }
        }

        private static Label Piece(Container parent, string text) =>
            new Label { Parent = parent, Text = text, AutoSizeWidth = true, Height = 22, Font = Theme.BodyFont, TextColor = Theme.Head, VerticalAlignment = VerticalAlignment.Middle };

        public void Dispose() => _root.Dispose();
    }
}
