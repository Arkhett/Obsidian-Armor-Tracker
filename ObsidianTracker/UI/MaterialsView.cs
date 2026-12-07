using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using ObsidianTracker.Core;

namespace ObsidianTracker.UI
{
    /// <summary>
    /// The Materials tab: every material with have / need, trading post prices and gold to finish,
    /// filtered by group (Buy, Farm, time-gated, Craft). Open materials first, finished ones last.
    /// Each group has its own colour (stripe on the row, pill, filter button tooltip); money shows with coin icons.
    /// </summary>
    internal sealed class MaterialsView
    {
        /// <summary>Filter buttons; History uses the same ones.</summary>
        internal static readonly string[] Groups ={ "All", "Buy", "Farm", "Farm (time-gated)", "Craft" };

        private readonly FlowPanel _root;
        private readonly FlowPanel _summary;
        private readonly FlowPanel _list;
        private readonly List<StandardButton> _filters = new List<StandardButton>();
        private readonly int _w;
        private string _group = "All";
        private TrackerModel _model;

        public MaterialsView(Container parent)
        {
            _root = new FlowPanel
            {
                Parent = parent, Size = parent.ContentRegion.Size,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 8),
            };
            _w = _root.Width - Ui.ScrollW;

            var bar = new FlowPanel { Parent = _root, Width = _w, Height = 32, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0) };
            foreach (var g in Groups)
            {
                var b = new StandardButton { Parent = bar, Text = g, Width = g.Length > 6 ? 150 : 80 };
                b.Click += (s, e) => { _group = g; Redraw(); };
                _filters.Add(b);
            }
            _summary = new FlowPanel
            {
                Parent = _root, Width = _w, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(8, 4),
            };
            Ui.Cell(_summary, _w, "Waiting for the first refresh...", Theme.Muted, big: true);
            _list = new FlowPanel
            {
                Parent = _root, Size = new Point(_root.Width, _root.Height - 84),
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, Theme.RowGap), CanScroll = true,
            };
        }

        public void Show(TrackerModel model)
        {
            _model = model;
            Redraw();
        }

        private void Redraw()
        {
            foreach (var b in _filters) b.Enabled = b.Text != _group;
            if (_model == null) return;
            var M = _model;

            var mats = M.Mats.Where(m => !m.Def.InfoOnly && (_group == "All" || m.Def.Group == _group))
                             .OrderBy(m => m.Left <= 0 ? 1 : 0).ToList();
            var goldLeft = mats.Sum(m => m.GoldLeft);             // gold
            var walletCopper = M.Acc.Wallet.Get(1);
            var wallet = Text.Gold(walletCopper);

            // Summary: "12 of 40 still needed · to buy: [coins] · wallet: [coins] · you can buy it all now / short by [coins]"
            _summary.ClearChildren();
            new Badge(mats.Count(m => m.Left > 0) + " of " + mats.Count + " still needed", Theme.Warn) { Parent = _summary };
            Piece("To buy the rest:");
            Ui.Coins(_summary, (long)(goldLeft * 10000), big: true);
            Piece("   Wallet:");
            Ui.Coins(_summary, walletCopper, big: true);
            if (goldLeft > 0)
            {
                if (wallet >= goldLeft) new Badge("you can buy it all now", Theme.Good) { Parent = _summary };
                else
                {
                    new Badge("short by", Theme.Bad) { Parent = _summary };
                    Ui.Coins(_summary, (long)((goldLeft - wallet) * 10000), big: true);
                }
            }

            _list.ClearChildren();
            // icon | Material | Have / need | Left | Buy order / sell (each) | Gold to finish | Group | TP Wiki Guide
            var cols = Ui.Columns(_w - 16 - ItemUi.IconSize - ItemUi.ButtonsW - 2 * Ui.ColGap, 24, 18, 8, 22, 12);
            var head = Ui.Row(_list, _w);
            new Panel { Parent = head, Width = 8 + ItemUi.IconSize, Height = 1 };
            for (var i = 0; i < cols.Length; i++)
                Ui.SmallHead(head, cols[i], new[] { "Material", "Have / need", "Left", "Buy order / sell (each)", "Gold to finish", "Group" }[i]);
            foreach (var m in mats)
            {
                var done = m.Left <= 0;
                var row = Ui.RowCard(_list, _w, Theme.Group(m.Def.Group));
                ItemUi.Icon(row, M, m);
                ItemUi.Name(row, cols[0], M, m);
                Ui.Bar(row, cols[1] - 10, m.Pct, done ? Theme.Good : Theme.Group(m.Def.Group), Ui.Count(m.Have, m.Need));
                Ui.Cell(row, cols[2], done ? "done" : m.Left.ToString("N0"), done ? Theme.Good : Theme.TitleC);
                if (m.Tradable)
                {
                    var prices = Ui.CoinCell(row, cols[3], m.Buy);
                    Ui.Cell(prices, 10, "/", Theme.Muted).Width = 8;
                    Ui.Coins(prices, m.Sell);
                }
                else Ui.Cell(row, cols[3], "not tradable", Theme.Muted);
                if (m.GoldLeft > 0) Ui.CoinCell(row, cols[4], (long)(m.GoldLeft * 10000));
                else Ui.Cell(row, cols[4], "-", Theme.Muted);
                var grp = new FlowPanel { Parent = row, Width = cols[5], HeightSizingMode = SizingMode.AutoSize };
                new Badge(m.Def.Group, Theme.Group(m.Def.Group)) { Parent = grp };
                ItemUi.Buttons(row, m);
            }
        }

        private void Piece(string text) =>
            new Blish_HUD.Controls.Label { Parent = _summary, Text = text, AutoSizeWidth = true, Height = 22, Font = Theme.BodyFont, TextColor = Theme.Head, VerticalAlignment = Blish_HUD.Controls.VerticalAlignment.Middle };

        public void Dispose() => _root.Dispose();
    }
}
