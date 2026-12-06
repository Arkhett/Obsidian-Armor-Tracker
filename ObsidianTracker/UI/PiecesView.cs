using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using ObsidianTracker.Core;

namespace ObsidianTracker.UI
{
    /// <summary>
    /// The Pieces tab: one card per armor piece in craft order (status pill, % bar, gold still to buy with coin icons).
    /// "Parts" expands a card into its part list; materials are shared out in craft order, so the first piece takes from the pool first.
    /// </summary>
    internal sealed class PiecesView
    {
        private readonly FlowPanel _root;
        private readonly FlowPanel _summary;
        private readonly FlowPanel _list;
        private readonly int _w;
        private readonly HashSet<string> _expanded = new HashSet<string>();
        private TrackerModel _model;

        public PiecesView(Container parent)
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
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 6), CanScroll = true,
            };
        }

        public void Show(TrackerModel model)
        {
            _model = model;
            Redraw();
        }

        // Expanding rebuilds the list (no Visible toggling, so the flow layout stays right).
        private void Redraw()
        {
            if (_model == null) return;
            var M = _model;
            var pieces = Views.Pieces(M).OrderBy(p => p.Piece.Order).ToList();
            var crafted = pieces.Count(p => p.Crafted);

            _summary.ClearChildren();
            new Badge(crafted + " of " + pieces.Count + " pieces crafted", crafted == pieces.Count ? Theme.Good : Theme.Warn) { Parent = _summary };
            new Label { Parent = _summary, Text = "Gold still to buy:", AutoSizeWidth = true, Height = 22, Font = Theme.BodyFont, TextColor = Theme.Head, VerticalAlignment = VerticalAlignment.Middle };
            Ui.Coins(_summary, (long)(pieces.Sum(p => p.LeftGold) * 10000), big: true);
            new Label { Parent = _summary, Text = "   materials go to pieces in craft order", AutoSizeWidth = true, Height = 22, Font = Theme.SmallFont, TextColor = Theme.Muted, VerticalAlignment = VerticalAlignment.Middle };

            _list.ClearChildren();
            var cols = Ui.Columns(_w - 16 - 90 - Ui.ColGap, 30, 16, 20, 16);
            foreach (var p in pieces)
            {
                var done = p.Crafted || p.Pct >= 1;
                var color = p.Crafted ? Theme.Good : (p.Pct >= 1 ? Theme.Info : Theme.Warn);
                var card = new Card
                {
                    Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, Background = Theme.Card, Stripe = color,
                    FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(10, 8),
                };
                var head = Ui.Row(card, _w - 20);
                var name = Ui.Cell(head, cols[0], p.Piece.Order + ". " + p.Piece.Slot, Theme.TitleC, p.Piece.Type, big: true);
                name.Font = Theme.SectionFont;
                name.ShowShadow = true;
                var st = new FlowPanel { Parent = head, Width = cols[1], HeightSizingMode = SizingMode.AutoSize };
                new Badge(p.StatusLabel, color) { Parent = st };
                Ui.Bar(head, cols[2] - 10, p.Pct, color, $"{p.Pct:P0}  ({p.PartsDone}/{p.Parts.Count} parts)");
                if (p.Crafted) Ui.Cell(head, cols[3], "", Theme.Muted);
                else Ui.CoinCell(head, cols[3], (long)(p.LeftGold * 10000)).BasicTooltipText = "Gold still to buy (buy-order prices). Whole piece: " + Ui.Gold(p.FullGold);
                Ui.Cell(head, cols[4], p.Crafted || p.FarmLeft == 0 ? "" : p.FarmLeft + " part(s) to farm", Theme.Muted);
                var slot = p.Piece.Slot;
                var open = _expanded.Contains(slot);
                var b = new StandardButton { Parent = head, Text = open ? "Hide" : "Parts", Width = 90 };
                b.Click += (s, e) => { if (!_expanded.Remove(slot)) _expanded.Add(slot); Redraw(); };
                if (!string.IsNullOrEmpty(p.Piece.Gift))
                    Ui.Cell(card, _w - 20, p.Piece.Gift, Theme.Accent);
                if (open) AddParts(card, M, p);
            }
        }

        private void AddParts(Container card, TrackerModel M, PieceRow p)
        {
            var w = _w - 40;
            // icon | Part (gift / via) | Have / need | Gold left | TP Wiki
            var cols = Ui.Columns(w - 16 - ItemUi.IconSize - ItemUi.ButtonsW - 2 * Ui.ColGap, 42, 25);
            foreach (var part in p.Parts)
            {
                var ok = part.Pct >= 1;
                var row = Ui.RowCard(card, w, ok ? Theme.Good : null);
                var m = M.ByKey.Get(part.Key);
                var sub = string.Join(" / ", new[] { part.Gift, part.Via }.Where(x => !string.IsNullOrEmpty(x)));
                var text = part.Name + (sub.Length > 0 ? "  -  " + sub : "");
                if (m != null) { ItemUi.Icon(row, M, m); ItemUi.Name(row, cols[0], M, m, text); }
                else { new Panel { Parent = row, Width = ItemUi.IconSize, Height = 1 }; Ui.Cell(row, cols[0], text); }
                Ui.Bar(row, cols[1] - 10, part.Pct, ok ? Theme.Good : Theme.Warn, Ui.Count(part.Have, part.Need));
                if (part.Tradable && (part.LeftGold ?? 0) > 0) Ui.CoinCell(row, cols[2], (long)(part.LeftGold.Value * 10000));
                else Ui.Cell(row, cols[2], ok ? "" : (part.Tradable ? "-" : "farm"), Theme.Muted);
                if (m != null) ItemUi.Buttons(row, m);
            }
        }

        public void Dispose() => _root.Dispose();
    }
}
