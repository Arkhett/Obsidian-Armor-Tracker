// Settings tab: the module's options on one page, each control bound to a Blish HUD setting.
// Built by the main window part of the module and disposed with it.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;

using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The Settings tab: the module's options on one page (armor weight, HUD strip and its look, map banner, event reminders).
    /// Each option explains itself in a hover tooltip. Each control writes its <see cref="SettingEntry{T}"/> and follows it back,
    /// so Blish HUD's module settings page and a strip drag stay in sync.
    /// </summary>
    internal sealed class OptionsView : IDisposable
    {
        private const int LabelW = 170, RowH = 32;
        private readonly List<Action> _unhook = new List<Action>();
        private readonly FlowPanel _list, _warn;
        private readonly int _w;
        private string _warnKey;

        /// <summary>Builds the Settings tab in <paramref name="parent"/>; each argument is the setting its control edits.</summary>
        public OptionsView(Panel parent, SettingEntry<string> set, IList<SetDef> sets, SettingEntry<ArmorWeight> weight, SettingEntry<bool> suffused, SettingEntry<bool> singlePiece, StripSettings strip,
                           SettingEntry<bool> banner, SettingEntry<int> bannerSeconds, SettingEntry<bool> reminders, SettingEntry<bool> showTips,
                           SettingEntry<int> guideSize, SettingEntry<string> colors, SettingEntry<int> shardSilver)
        {
            _w = parent.Width - 30;
            _list = new FlowPanel
            {
                Parent = parent, Size = parent.Size, CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 6), OuterControlPadding = new Vector2(10, 6),
            };

            // API problems in red on top (hidden while there are none); filled by SetWarnings.
            _warn = new FlowPanel
            {
                Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, Visible = false,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4),
            };

            new Heading("What legendary armor to track?", _w) { Parent = _list };
            Pick("Legendary armor", "The armor set the whole module follows: tabs, guides and colours. Each set keeps its own progress.",
                 set, sets.Select(d => d.Name).ToArray(), n => sets.FirstOrDefault(d => d.Name == n)?.Id ?? set.Value,
                 id => sets.FirstOrDefault(d => d.Id == id)?.Name ?? id);

            new Heading("Armor", _w) { Parent = _list };
            var current = sets.FirstOrDefault(d => d.Id == set.Value) ?? SetDef.Obsidian();
            var weightRow = Pick("Armor weight", "Which weight of the set the tabs follow. Changing it reads the account again.",
                 weight, Enum.GetNames(typeof(ArmorWeight)), s => (ArmorWeight)Enum.Parse(typeof(ArmorWeight), s));
            if (current.Has("suffused"))
                Toggle(weightRow, suffused, "Suffused/Slumbering (tier 2)",
                   "Also follow the tier 2 skins: the Runestone and Tincture rows on the Today tab, and on the Pieces tab the tier 2 info with the Suffused and Slumbering (no effects) skins you have unlocked. Off hides them.", 230);
            else if (current.Has("variants"))
                Toggle(weightRow, suffused, current.VariantsLabel, current.VariantsDescription, 230);
            Toggle(weightRow, singlePiece, "Farm a single piece",
                   "Replaces the Pieces tab's \"Farm first\" tick with \"Farm only this piece\". With a piece ticked, every tab and the HUD strip count that piece alone: "
                   + "needs, progress, gold, finish date, History and the piece's collection (Obsidian). Spare materials still count the whole set, so nothing another piece needs shows as spare.", 170);

            new Heading("HUD strip", _w) { Parent = _list };
            Toggle(strip.Show, "Show HUD strip",
                   "Small box on the game screen with the next timed tasks, today's progress and the finish date. Drag it to move it, click it to open the tracker.");
            Slider("Next tasks shown", "How many upcoming timed tasks the strip lists (1 to " + StripSettings.MaxNext + ").", strip.Next, 1, StripSettings.MaxNext);
            SizeSlider("Text size", "Size of the strip's text. Drag to change it.", strip.Size);
            Pick("Text colour", "Timing: green while the next task is on, amber when it starts soon. The others are fixed colours.",
                 strip.TextColor, StripSettings.TextColors.Keys.ToArray(), s => s);
            Pick("Background", "Colour of the box behind the text.", strip.Back, StripSettings.Backs.Keys.ToArray(), s => s);
            Slider("Background opacity", "0 = no box, only text; 100 = solid.", strip.Opacity, 0, 100);

            new Heading("Guides", _w) { Parent = _list };
            SizeSlider("Text size", "Size of all text in the Guides tab except the titles: grey notes and the notice included. Drag to change it.", guideSize);

            new Heading("Craft & Forge", _w) { Parent = _list };
            Slider("Spirit Shard value (silver)", "What one Spirit Shard is worth to you. Mystic Forge promotions take Philosopher's Stones, 10 per Spirit Shard; "
                   + "their cost counts this value. 0 leaves them out of the gold, but the tab still names the shards used.", shardSilver, 0, 100);

            new Heading("Notices", _w) { Parent = _list };
            Toggle(banner, "Map arrival banner", "When you enter a map with Today tasks still to do, names them on screen.");
            Slider("Map banner seconds", "How long the map arrival banner stays on screen (1 to 10 seconds).", bannerSeconds, 1, 10);
            Toggle(reminders, "Event reminders", "Master switch for the reminders you turn on per task with Notification ON in the Today tab.");
            Toggle(showTips, "Today notices (warnings and tips)", "Off hides the whole Notices card at the bottom of the Today tab.");

            // Hidden until Show: the colour rows of every set take a lot of room. Open/closed and the scroll survive the window
            // rebuild that a colour change of the shown set causes.
            var head = new FlowPanel { Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(12, 0) };
            new Heading("Customize colors", _w - 102) { Parent = head };
            var toggle = new StandardButton { Parent = head, Text = _colorsOpen ? "Hide" : "Show", Width = 90, BasicTooltipText = "Show or hide the colour settings of each armor." };
            var body = new FlowPanel
            {
                Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, Visible = _colorsOpen,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 6),
            };
            foreach (var d in sets) Colors(body, d, colors);
            toggle.Click += (s, e) =>
            {
                _colorsOpen = body.Visible = !body.Visible;
                toggle.Text = body.Visible ? "Hide" : "Show";
                if (!body.Visible) ColorPopup.Close();
                _list.RecalculateLayout();
            };
            _list.RecalculateLayout();
            _list.VerticalScrollOffset = _scroll;
        }

        /// <summary>The API problems at the top of the tab in red, with a heading; none hides the block.</summary>
        public void SetWarnings(IList<string> warnings)
        {
            var key = ApiHealth.Key(warnings);
            if (key == _warnKey) return;
            _warnKey = key;
            _warn.ClearChildren();
            _warn.Visible = warnings != null && warnings.Count > 0;
            if (_warn.Visible)
            {
                new Heading("API problems", _w) { Parent = _warn, Color = Theme.Bad };
                foreach (var w in warnings)
                    new Label { Parent = _warn, Width = _w, AutoSizeHeight = true, Text = Theme.Wrap(Theme.BodyFont, w, _w - 2), Font = Theme.BodyFont, TextColor = Theme.Bad };
            }
            _list.RecalculateLayout();
        }

        /// <summary>Whether the colour section is open; static so it survives the rebuild of this view.</summary>
        private static bool _colorsOpen;
        /// <summary>Scroll offset of the list at dispose; restored by the next instance.</summary>
        private static int _scroll;

        /// <summary>
        /// One armor's colours: a title with its Reset button, then a swatch and an RRGGBB box per colour. A swatch click opens
        /// a colour picker; Enter in the box keeps a typed colour. The window takes new colours of the armor it shows at once.
        /// </summary>
        private void Colors(Container parent, SetDef set, SettingEntry<string> colors)
        {
            var head = Row(parent);
            new Label { Parent = head, Text = set.Name, Width = LabelW + 120, Height = RowH, TextColor = Theme.TitleC, Font = Theme.BodyFont, VerticalAlignment = VerticalAlignment.Middle };
            var reset = new StandardButton { Parent = head, Text = "Reset", Width = 90, BasicTooltipText = "Back to the module's colours for " + set.Name + "." };
            reset.Click += (s, e) => colors.Value = Palette.Reset(colors.Value, set.Id);

            const int CellW = 230;
            var grid = new FlowPanel { Parent = parent, Width = _w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(12, 4) };
            var update = new List<Action>();
            foreach (var c in Palette.Editable)
            {
                var key = c.Key;
                var tip = Ui.Tip(c.Tip + "\nClick the swatch to pick a colour, or type it as RRGGBB (e.g. E1B950) and press Enter.");
                var cell = new FlowPanel { Parent = grid, Width = CellW, Height = RowH, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0), BasicTooltipText = tip };
                new Label { Parent = cell, Text = c.Label, Width = 100, Height = RowH, TextColor = Theme.Text, Font = Theme.SmallFont, VerticalAlignment = VerticalAlignment.Middle, BasicTooltipText = tip };
                var swatch = new Panel { Parent = cell, Width = 22, Height = 22, Top = 5, BasicTooltipText = tip };
                var box = new TextBox { Parent = cell, Width = 84, BasicTooltipText = tip };
                void Refresh()
                {
                    var hex = Palette.Current(set, colors.Value, key);
                    box.Text = hex;
                    if (Palette.TryHex(hex, out var rgb)) swatch.BackgroundColor = new Color(rgb[0], rgb[1], rgb[2]);
                }
                swatch.Click += (s, e) => ColorPopup.Show(swatch, box.Text, hex => colors.Value = Palette.With(colors.Value, set.Id, key, hex));
                box.EnterPressed += (s, e) =>
                {
                    if (Palette.TryHex(box.Text, out _)) colors.Value = Palette.With(colors.Value, set.Id, key, box.Text);
                    else Refresh();
                };
                Refresh();
                update.Add(Refresh);
            }
            Follow(colors, () => { foreach (var u in update) u(); });
        }

        private FlowPanel Row(Container parent = null) => new FlowPanel
        {
            Parent = parent ?? _list, Width = _w, Height = RowH, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(12, 0),
        };

        private FlowPanel Labeled(string text, string tip)
        {
            var row = Row();
            tip = tip == null ? null : Ui.Tip(tip);
            row.BasicTooltipText = tip;
            new Label { Parent = row, Text = text, Width = LabelW, Height = RowH, TextColor = Theme.Text, Font = Theme.BodyFont, BasicTooltipText = tip };
            return row;
        }

        /// <summary>A checkbox bound both ways to a bool setting.</summary>
        private void Toggle(SettingEntry<bool> entry, string text, string tip) => Toggle(Row(), entry, text, tip);

        /// <summary>A checkbox bound both ways to a bool setting, added to <paramref name="row"/>.</summary>
        private void Toggle(Container row, SettingEntry<bool> entry, string text, string tip, int width = 300)
        {
            var box = new Checkbox { Parent = row, Text = text, Width = width, Checked = entry.Value, BasicTooltipText = tip };
            box.CheckedChanged += (s, e) => { if (entry.Value != e.Checked) entry.Value = e.Checked; };
            Follow(entry, () => box.Checked = entry.Value);
        }

        /// <summary>A dropdown bound both ways to a setting, shown as text.</summary>
        private FlowPanel Pick<T>(string text, string tip, SettingEntry<T> entry, string[] items, Func<string, T> parse, Func<T, string> show = null)
        {
            show = show ?? (v => v.ToString());
            var row = Labeled(text, tip);
            var pick = new Dropdown { Parent = row, Width = 240, BasicTooltipText = tip };
            foreach (var i in items) pick.Items.Add(i);
            pick.SelectedItem = show(entry.Value);
            pick.ValueChanged += (s, e) => { var v = parse(e.CurrentValue); if (!Equals(v, entry.Value)) entry.Value = v; };
            Follow(entry, () => pick.SelectedItem = show(entry.Value));
            return row;
        }

        /// <summary>A slider with its number, bound both ways to an int setting.</summary>
        private void Slider(string text, string tip, SettingEntry<int> entry, int min, int max)
        {
            var row = Labeled(text, tip);
            var bar = new TrackBar { Parent = row, Width = 260, MinValue = min, MaxValue = max, Value = MathHelper.Clamp(entry.Value, min, max), SmallStep = true, BasicTooltipText = tip };
            var num = new Label { Parent = row, Width = 60, Height = RowH, Text = entry.Value.ToString(), TextColor = Theme.Muted, Font = Theme.BodyFont };
            bar.ValueChanged += (s, e) => { var v = (int)Math.Round(e.Value); if (v != entry.Value) entry.Value = v; num.Text = v.ToString(); };
            Follow(entry, () => { bar.Value = MathHelper.Clamp(entry.Value, min, max); num.Text = entry.Value.ToString(); });
        }

        /// <summary>
        /// A text size bar: it snaps to the sizes Blish has fonts for (<see cref="Theme.TextSizes"/>, 11 to 36) and saves the
        /// size in points; the number beside it shows the size.
        /// </summary>
        private void SizeSlider(string text, string tip, SettingEntry<int> entry)
        {
            var row = Labeled(text, tip);
            int last = Theme.TextSizes.Length - 1;
            var bar = new TrackBar { Parent = row, Width = 260, MinValue = 0, MaxValue = last, Value = Theme.SizeIndex(entry.Value), SmallStep = true, BasicTooltipText = tip };
            var num = new Label { Parent = row, Width = 60, Height = RowH, TextColor = Theme.Muted, Font = Theme.BodyFont };
            void Shown() => num.Text = Theme.TextSizes[Theme.SizeIndex(entry.Value)] + " pt";
            Shown();
            bar.ValueChanged += (s, e) =>
            {
                var pt = Theme.TextSizes[MathHelper.Clamp((int)Math.Round(e.Value), 0, last)];
                if (pt != entry.Value) entry.Value = pt;
                Shown();
            };
            Follow(entry, () => { bar.Value = Theme.SizeIndex(entry.Value); Shown(); });
        }

        /// <summary>Calls <paramref name="update"/> when <paramref name="entry"/> changes from elsewhere; the handler is removed on dispose.</summary>
        private void Follow<T>(SettingEntry<T> entry, Action update)
        {
            EventHandler<Blish_HUD.ValueChangedEventArgs<T>> h = (s, e) => update();
            entry.SettingChanged += h;
            _unhook.Add(() => entry.SettingChanged -= h);
        }

        /// <summary>Unhooks every setting handler, remembers the scroll offset and disposes the list.</summary>
        public void Dispose()
        {
            foreach (var u in _unhook) u();
            _scroll = _list.VerticalScrollOffset; // the colour picker stays open: a colour change rebuilds this view under it
            _list.Dispose();
        }
    }
}
