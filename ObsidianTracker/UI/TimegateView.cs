using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using ObsidianTracker.Core;

namespace ObsidianTracker.UI
{
    /// <summary>
    /// The Timegate Plan tab: a headline card with the bottleneck, each time-gated resource as a row card
    /// (progress bar, your pace, days left in a coloured pill), then the unlocks and Arcanum collections the set needs.
    /// </summary>
    internal sealed class TimegateView
    {
        private readonly FlowPanel _root;
        private readonly int _w;

        public TimegateView(Container parent)
        {
            _root = new FlowPanel
            {
                Parent = parent, Size = parent.ContentRegion.Size,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, Theme.RowGap), CanScroll = true,
            };
            _w = _root.Width - Ui.ScrollW;
            Ui.Cell(_root, _w, "Waiting for the first refresh...", Theme.Muted, big: true);
        }

        public void Show(TrackerModel M)
        {
            _root.ClearChildren();
            var plan = Views.Timegates(M);

            // Headline card: bottleneck icon + text in the urgency colour.
            var urg = Theme.Of(plan.Bottleneck?.Urgency ?? Urgency.None);
            var hero = Ui.RowCard(_root, _w, urg);
            hero.Background = Theme.Card;
            hero.OuterControlPadding = new Vector2(12, 10);
            if (plan.Bottleneck != null) ItemUi.Icon(hero, M, plan.Bottleneck.Mat);
            var txt = Ui.Cell(hero, _w - 80, plan.BottleneckText, urg, big: true);
            txt.Font = Theme.SectionFont;
            txt.ShowShadow = true;

            Ui.Title(_root, "Time-gated materials", _w);
            // icon | Resource | Have / need | Your pace/day | Max/day | Days (you) | Days (max) | Limit
            var cols = Ui.Columns(_w - 16 - ItemUi.IconSize - Ui.ColGap, 22, 16, 12, 8, 10, 10);
            var head = Ui.Row(_root, _w);
            new Panel { Parent = head, Width = 8 + ItemUi.IconSize, Height = 1 };
            var titles = new[] { "Resource", "Have / need", "Your pace / day", "Max / day", "Days (you)", "Days (max)", "Limit" };
            for (var i = 0; i < cols.Length; i++) Ui.SmallHead(head, cols[i], titles[i]);
            foreach (var r in plan.Rows)
            {
                var color = r.Mat.Left <= 0 ? Theme.Good : Theme.Of(r.Urgency);
                var row = Ui.RowCard(_root, _w, color);
                var tip = string.Join("\n", new[] { r.Gate.Gate, r.Gate.Extra, r.Gate.Competes, r.Mat.Def.How }.Where(s => !string.IsNullOrEmpty(s)));
                ItemUi.Icon(row, M, r.Mat);
                ItemUi.Name(row, cols[0], M, r.Mat).BasicTooltipText = ItemUi.Tip(M, r.Mat) + "\n\n" + tip;
                Ui.Bar(row, cols[1] - 10, r.Mat.Pct, color, Ui.Count(r.Mat.Have, r.Mat.Need));
                Ui.Cell(row, cols[2], r.PaceText);
                Ui.Cell(row, cols[3], r.Gate.PerDay.HasValue ? r.Gate.PerDay.Value.ToString("0.#") : "-", Theme.Muted);
                var days = new FlowPanel { Parent = row, Width = cols[4], HeightSizingMode = SizingMode.AutoSize };
                new Badge(r.DaysYouText, color) { Parent = days };
                Ui.Cell(row, cols[5], r.DaysMaxText, Theme.Muted);
                Ui.Cell(row, cols[6], r.Gate.Gate, Theme.Muted, tip);
            }

            Ui.Title(_root, "Required unlocks", _w);
            var uc = Ui.Columns(_w - 16 - 20 - Ui.ColGap, 45);
            foreach (var u in Views.Unlocks(M))
            {
                var c = u.Done == true ? Theme.Good : (u.Done == false ? Theme.Bad : Theme.Warn);
                var row = Ui.RowCard(_root, _w, c);
                StatusIcon(row, u.Done, u.StatusLabel);
                Ui.Cell(row, uc[0], u.Def.What, u.Done == true ? Theme.Muted : Theme.TitleC);
                Ui.Cell(row, uc[1], u.Details, Theme.Muted);
            }

            Ui.Title(_root, "Arcanum collections", _w);
            foreach (var a in Views.Arcanum(M))
            {
                var row = Ui.RowCard(_root, _w, a.Done ? Theme.Good : Theme.Bad);
                StatusIcon(row, a.Done, a.Done ? "Done" : "To do");
                Ui.Cell(row, uc[0], a.Piece.Slot + ": " + a.Slot.Collection, a.Done ? Theme.Muted : Theme.TitleC,
                    string.Join("\n", new[] { a.Slot.Boss, a.Slot.Where }.Where(s => !string.IsNullOrEmpty(s))));
                Ui.Cell(row, uc[1], a.Progress, Theme.Muted);
            }
        }

        /// <summary>Green check when done, red cross when not, amber pill when unknown.</summary>
        internal static void StatusIcon(Container parent, bool? done, string tip)
        {
            if (done == null) { new Badge("?", Theme.Warn) { Parent = parent, Width = 20, BasicTooltipText = tip }; return; }
            new Image { Parent = parent, Size = new Point(20, 20), Texture = done.Value ? Theme.CheckIcon : Theme.CrossIcon, BasicTooltipText = tip };
        }

        public void Dispose() => _root.Dispose();
    }
}
