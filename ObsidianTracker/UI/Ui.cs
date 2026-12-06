using System;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using ObsidianTracker.Core;

namespace ObsidianTracker.UI
{
    /// <summary>Small building blocks shared by the tabs: table cells, rows, separators, progress bars and money text.</summary>
    internal static class Ui
    {
        public const int ColGap = 14, ScrollW = 24;

        // Kept as names for the tabs; the values come from Theme.
        public static readonly Color Head = Theme.Head;
        public static readonly Color Good = Theme.Good;
        public static readonly Color Warn = Theme.Warn;
        public static readonly Color Bad = Theme.Bad;

        /// <summary>A wrapping text cell of fixed width.</summary>
        public static Label Cell(Container parent, int width, string text, Color? color = null, string tip = null, bool big = false)
        {
            var l = new Label
            {
                Parent = parent, Width = width, AutoSizeHeight = true, WrapText = true, Text = text ?? "",
                TextColor = color ?? Theme.Text, BasicTooltipText = string.IsNullOrEmpty(tip) ? null : tip,
            };
            if (big) l.Font = GameService.Content.DefaultFont16;
            return l;
        }

        /// <summary>A left-to-right row that grows with its tallest cell.</summary>
        public static FlowPanel Row(Container parent, int width) => new FlowPanel
        {
            Parent = parent, Width = width, HeightSizingMode = SizingMode.AutoSize,
            FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(ColGap, 0),
        };

        public static Label SmallHead(Container parent, int width, string text) =>
            new Label { Parent = parent, Width = width, AutoSizeHeight = true, WrapText = true, Text = text ?? "", Font = Theme.SmallFont, TextColor = Theme.Head };

        public static void Separator(Container parent, int width) =>
            new Panel { Parent = parent, Width = width, Height = 1, BackgroundColor = Theme.Line };

        public static Heading Title(Container parent, string text, int width = 600) => new Heading(text, width) { Parent = parent };

        /// <summary>A progress bar filled to <paramref name="pct"/> (0..1), with optional text on it.</summary>
        public static Bar Bar(Container parent, int width, double pct, Color color, string label = null) =>
            new Bar(pct, color, label) { Parent = parent, Width = width };

        /// <summary>A table row card: dark background, hover highlight, optional coloured stripe.</summary>
        public static Card RowCard(Container parent, int width, Color? stripe = null) => new Card
        {
            Parent = parent, Width = width, HeightSizingMode = SizingMode.AutoSize, Stripe = stripe,
            FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(ColGap, 0), OuterControlPadding = new Vector2(8, 5),
        };

        /// <summary>Money with coin icons.</summary>
        public static CoinLabel Coins(Container parent, long? copper, bool big = false) =>
            new CoinLabel(copper, big ? Theme.BodyFont : null) { Parent = parent };

        /// <summary>A cell holding money: the coins, then optional small text after them.</summary>
        public static FlowPanel CoinCell(Container parent, int width, long? copper, bool big = false)
        {
            var box = new FlowPanel { Parent = parent, Width = width, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(6, 2) };
            Coins(box, copper, big);
            return box;
        }

        /// <summary>Splits <paramref name="total"/> into columns by percent; the last column takes the rest.</summary>
        public static int[] Columns(int total, params int[] percents)
        {
            var free = total - (percents.Length) * ColGap;
            var cols = percents.Select(p => free * p / 100).ToArray();
            return cols.Concat(new[] { free - cols.Sum() }).ToArray();
        }

        /// <summary>Copper as "1g 23s 45c"; "-" when there is no price.</summary>
        public static string Coin(long? copper)
        {
            if (!copper.HasValue || copper.Value <= 0) return "-";
            long c = copper.Value, g = c / 10000, s = c / 100 % 100;
            return g > 0 ? $"{g:N0}g {s}s" : (s > 0 ? $"{s}s {c % 100}c" : $"{c}c");
        }

        public static string Gold(double gold) => gold <= 0 ? "-" : gold.ToString("N0") + " g";

        public static string Count(long have, long need) => have.ToString("N0") + " / " + need.ToString("N0");

        public static Color Of(Urgency u)
        {
            switch (u)
            {
                case Urgency.Done: return Good;
                case Urgency.Green: return Good;
                case Urgency.Yellow: return Warn;
                case Urgency.Red: return Bad;
                default: return Color.White;
            }
        }
    }
}
