using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using ObsidianTracker.Core;

namespace ObsidianTracker.UI
{
    /// <summary>
    /// The Map Gifts tab: one card per map with the gifts have / need bar, spare currency, lantern progress, vendor access,
    /// the next step (highlighted in gold), waypoints and every way to get a gift with a check / cross status.
    /// </summary>
    internal sealed class MapGiftsView
    {
        private readonly FlowPanel _root;
        private readonly FlowPanel _summary;
        private readonly FlowPanel _list;
        private readonly int _w;

        public MapGiftsView(Container parent)
        {
            _root = new FlowPanel
            {
                Parent = parent, Size = parent.ContentRegion.Size,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 8),
            };
            _w = _root.Width - Ui.ScrollW;
            _summary = new FlowPanel { Parent = _root, Width = _w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(8, 4) };
            Ui.Cell(_summary, _w, "Waiting for the first refresh...", Theme.Muted, big: true);
            _list = new FlowPanel
            {
                Parent = _root, Size = new Point(_root.Width, _root.Height - 40),
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 8), CanScroll = true,
            };
        }

        public void Show(TrackerModel M)
        {
            var rows = Views.MapGifts(M);
            _summary.ClearChildren();
            foreach (var r in rows)
                new Badge(r.Def.Map + "  " + Ui.Count(r.Mat.Have, r.Mat.Need), r.Mat.Left <= 0 ? Theme.Good : Theme.Warn) { Parent = _summary };
            _list.ClearChildren();

            const int labelW = 130, indent = 24;
            var inner = _w - 20;
            var valueW = inner - labelW - Ui.ColGap;
            foreach (var r in rows)
            {
                var done = r.Mat.Left <= 0;
                var card = new Card
                {
                    Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, Background = Theme.Card, Stripe = done ? Theme.Good : Theme.Accent,
                    FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(10, 8), Hover = false,
                };
                var head = Ui.Row(card, inner);
                ItemUi.Icon(head, M, r.Mat);
                var titleW = inner - ItemUi.IconSize - 2 * 64 - ItemUi.ButtonsW - 180 - 5 * Ui.ColGap;
                var title = Ui.Cell(head, titleW, r.Def.Map, Theme.TitleC, ItemUi.Tip(M, r.Mat), big: true);
                title.Font = Theme.SectionFont;
                title.ShowShadow = true;
                Ui.Bar(head, 180, r.Mat.Pct, done ? Theme.Good : Theme.Warn, r.Mat.Name + "  " + Ui.Count(r.Mat.Have, r.Mat.Need));
                TodayView.AddWp(head, r.Def.Wp, r.Def.WpName);
                TodayView.AddWp(head, r.Def.Wp2, r.Def.Wp2Name);
                ItemUi.Buttons(head, r.Mat);

                // The next step stands out: gold text on a tinted strip.
                var next = Ui.RowCard(card, inner, done ? Theme.Good : Theme.Accent);
                next.Background = (done ? Theme.Good : Theme.Accent) * 0.12f;
                next.Hover = false;
                Ui.SmallHead(next, labelW - 10, "Next");
                Ui.Cell(next, valueW - 10, r.Next, done ? Theme.Good : Theme.Accent, null, big: true);

                Line(card, labelW, valueW, "Spare currency", r.Spare, Theme.Text);
                Line(card, labelW, valueW, "Lanterns", r.Lanterns, Theme.Text);
                Line(card, labelW, valueW, "Vendor", r.Vendor, r.Vendor == "Yes" ? Theme.Good : Theme.Muted);

                Ui.SmallHead(card, inner, "Ways to get a gift");
                var mw = (inner - indent - 20 - 4 * Ui.ColGap - 64) / 2;
                foreach (var x in r.Methods)
                {
                    var ok = x.Status.StartsWith("DONE") || x.Status == "Unlocked";
                    var row = Ui.Row(card, inner);
                    new Panel { Parent = row, Width = indent, Height = 1 };
                    var tip = string.Join("\n", new[] { x.Def.How, Pre("Cost: ", x.Def.Cost), Pre("Repeat: ", x.Def.Repeat), Pre("", x.Def.Rec) }.Where(s => !string.IsNullOrEmpty(s)));
                    new Image { Parent = row, Size = new Point(20, 20), Texture = ok ? Theme.CheckIcon : Theme.CrossIcon, Tint = ok ? Color.White : Color.White * 0.45f, BasicTooltipText = x.Status };
                    Ui.Cell(row, mw, x.Def.Name, ok ? Theme.Muted : Theme.Text, tip);
                    Ui.Cell(row, mw, x.Status, ok ? Theme.Good : Theme.Muted, tip);
                    if (!string.IsNullOrEmpty(x.Def.Link))
                    {
                        var link = x.Def.Link;
                        var b = new StandardButton { Parent = row, Text = "Link", Width = 64, BasicTooltipText = link };
                        b.Click += (s, e) => TodayView.OpenLink(link);
                    }
                }
            }
        }

        private static void Line(Container card, int labelW, int valueW, string label, string value, Color color)
        {
            var row = Ui.Row(card, labelW + valueW + Ui.ColGap);
            Ui.SmallHead(row, labelW, label);
            Ui.Cell(row, valueW, value, color);
        }

        private static string Pre(string prefix, string s) => string.IsNullOrEmpty(s) ? null : prefix + s;

        public void Dispose() => _root.Dispose();
    }
}
