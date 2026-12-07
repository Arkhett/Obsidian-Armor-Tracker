using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Blish_HUD.Modules;
using Blish_HUD.Modules.Managers;
using Blish_HUD.Settings;
using Gw2Sharp.WebApi.V2.Models;
using Microsoft.Xna.Framework;
using ObsidianTracker.Api;
using ObsidianTracker.Core;
using ObsidianTracker.UI;
using Point = Microsoft.Xna.Framework.Point;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace ObsidianTracker
{
    /// <summary>The armor set the tracker follows, picked under Armor weight in the module settings.</summary>
    public enum ArmorWeight { Light, Medium, Heavy }

    /// <summary>
    /// Blish HUD entry point: reads the account through Blish HUD's Gw2Sharp client, runs Core and shows the tabs.
    /// Updates on load, on subtoken change, on the Update button, every 5 minutes while the window is open, and at daily reset.
    /// </summary>
    [Export(typeof(Module))]
    public class ObsidianTrackerModule : Module
    {
        private static readonly Logger Logger = Logger.GetLogger<ObsidianTrackerModule>();
        private static readonly TimeSpan AutoRefresh = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan DayRetry = TimeSpan.FromMinutes(1);
        private static readonly TokenPermission[] Needed =
        {
            TokenPermission.Account, TokenPermission.Inventories, TokenPermission.Characters,
            TokenPermission.Progression, TokenPermission.Unlocks, TokenPermission.Wallet,
        };

        internal ContentsManager ContentsManager => ModuleParameters.ContentsManager;
        internal Gw2ApiManager Gw2ApiManager => ModuleParameters.Gw2ApiManager;
        internal DirectoriesManager DirectoriesManager => ModuleParameters.DirectoriesManager;

        private CornerIcon _cornerIcon;
        private StandardWindow _window;
        private StandardButton _refresh;
        private TodayView _today;
        private TimegateView _timegates;
        private MaterialsView _materials;
        private PiecesView _pieces;
        private MapGiftsView _mapGifts;
        private HistoryView _history;
        private GuidesView _guides;
        private static readonly string[] TabNames = { "Today", "Timegate Plan", "Materials", "Pieces", "Map Gifts", "History", "Guides" };
        // Menu icons: item icons from the render service (Mystic Coin, Mystic Clover, Obsidian Shard, Amalgamated Gemstone, Gift of Exploration, Coarse Book Cover, Tome of Knowledge).
        private static readonly string[] TabIcons =
        {
            "https://render.guildwars2.com/file/AB0317DF5B0E1BA47436A5420248660765154C08/62864.png",
            "https://render.guildwars2.com/file/FE9DC3E10D4B2AE16DADEB07CF28A058570E2EF3/455855.png",
            "https://render.guildwars2.com/file/AE16FCC326D80A3906B17B6A75E8A91980BE4670/434362.png",
            "https://render.guildwars2.com/file/35BC2D35511C806348730A5E63152B2E260D4A5C/919363.png",
            "https://render.guildwars2.com/file/B0051EB5FF730C9EF7C2A3781D3F9B732D4D1A55/455857.png",
            "https://render.guildwars2.com/file/D90CB863E7F4E4BCD458DE0575CC5745570F9D04/1201865.png",
            "https://render.guildwars2.com/file/1932B731E2F70F2F1E3D453A4B7C26B24CF647C0/603246.png",
        };
        private const int NavW = 230, NavGap = 12, FooterH = 210, TitleH = 44;
        private readonly List<MenuItem> _menuItems = new List<MenuItem>();
        private readonly List<Panel> _tabPanels = new List<Panel>();
        // Tabs 0-5 show account data for the picked weight; each has a body and a note shown instead while there is no model.
        private const int AccountTabs = 6;
        private readonly List<Panel> _bodies = new List<Panel>();
        private readonly List<Label> _notes = new List<Label>();
        private Label _resets, _updated;
        private LoadingSpinner _spinner;
        private int _tab;
        private SettingEntry<ArmorWeight> _weight;

        // Null when the picked weight has no data yet; set on the UI thread, read by refreshes.
        private volatile Req _req;
        private string _statePath, _cachePath;
        private TrackerState _state;
        // Guards _state: refreshes write it on a worker thread, ticks on the UI thread.
        private readonly object _stateLock = new object();
        private readonly EventNotifier _notifier = new EventNotifier();

        private int _refreshing;
        private DateTime _lastRefreshUtc = DateTime.MinValue, _lastSecond = DateTime.MinValue;
        private TrackerModel _model;
        // Set by a worker thread, picked up by Update on the UI thread.
        private volatile TrackerModel _pendingModel;
        // The pending model's API times (data age, renewals); picked up with it.
        private volatile AccountSnapshot _pendingTimes;
        // UI thread: when the API made the shown account data, and the parts it renews only every few minutes.
        private DateTime _dataUtc;
        private List<Renewal> _renewals = new List<Renewal>();
        private volatile string _pendingMessage;
        // A refresh failed while older numbers are shown; Update tells the user on the UI thread.
        private volatile bool _pendingFailNotice;
        // Set in Unload: a refresh still running must not start another one or write files.
        private volatile bool _unloaded;
        // Bumped on every weight change: a refresh that started before the change drops its model.
        private int _weightGen;
        // Set when a refresh is asked for while one runs (weight change); the running one starts another when it ends.
        private int _rerun;

        [ImportingConstructor]
        public ObsidianTrackerModule([Import("ModuleParameters")] ModuleParameters moduleParameters) : base(moduleParameters) { }

        protected override void DefineSettings(SettingCollection settings)
        {
            _weight = settings.DefineSetting("ArmorWeight", ArmorWeight.Light, () => "Armor weight",
                () => "Which Obsidian armor set to track: light, medium or heavy.");
        }

        /// <summary>Loads the embedded data for the picked weight; null when that weight has no data in the module yet.</summary>
        private static Req LoadReq(ArmorWeight weight)
        {
            var name = "ObsidianTracker.Data.req." + weight.ToString().ToLowerInvariant() + ".json";
            using (var s = typeof(ObsidianTrackerModule).Assembly.GetManifestResourceStream(name))
                return s == null ? null : Req.Load(s);
        }

        /// <summary>The Guides tab content; null when the embedded file is missing or broken.</summary>
        private static GuideBook LoadGuides()
        {
            try
            {
                using (var s = typeof(ObsidianTrackerModule).Assembly.GetManifestResourceStream("ObsidianTracker.Data.guides.json"))
                    return s == null ? null : GuideBook.Load(s);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not read guides.json.");
                return null;
            }
        }

        private void SelectTab(int tab)
        {
            _tab = tab;
            for (var i = 0; i < _tabPanels.Count; i++) _tabPanels[i].Visible = i == tab;
            _window.Subtitle = TabNames[tab];
        }

        /// <summary>Menu click: a top item opens its tab; a Guides sub-item opens Guides at that group.</summary>
        private void OnMenuSelected(object sender, ControlActivatedEventArgs e)
        {
            if (!(e.ActivatedControl is MenuItem item)) return;
            var i = _menuItems.IndexOf(item);
            if (i >= 0) { SelectTab(i); return; }
            SelectTab(TabNames.Length - 1);
            _guides.ShowGroup(item.Text);
        }

        /// <summary>"Guide" button: the Guides tab (marked in the menu) at the topic and section that cover material <paramref name="key"/>.</summary>
        private void OpenGuide(GuideBook book, string key)
        {
            if (book == null || _guides == null) return;
            var topic = book.ForMaterial(key, out var anchor);
            if (topic == null) return;
            // Blish throws on Select() of a MenuItem with children (the Guides item has one per group): mark the topic's group.
            var group = _menuItems[TabNames.Length - 1].Children.OfType<MenuItem>().FirstOrDefault(g => g.Text == topic.Group);
            SelectTab(TabNames.Length - 1);
            group?.Select();   // fires OnMenuSelected (opens the group's first topic); ShowTopic below replaces it
            _guides.ShowTopic(topic.Id, anchor);
        }

        /// <summary>
        /// Weight picked in the settings: forget the old model at once, so no tab keeps numbers from the other weight,
        /// show "Loading" (or "missing") on every account tab, and read the account again for the new weight.
        /// </summary>
        private void OnWeightChanged(object sender, ValueChangedEventArgs<ArmorWeight> e)
        {
            Interlocked.Increment(ref _weightGen);
            _req = LoadReq(e.NewValue);
            _pendingModel = null;
            _pendingMessage = null;
            _model = null;
            ShowMessage(_req == null ? MissingText(e.NewValue) : "Loading " + e.NewValue.ToString().ToLowerInvariant() + " armor...");
            if (_req != null) StartRefresh(true);
        }

        private static string MissingText(ArmorWeight w) =>
            w + " armor data is missing from the module. Reinstall the module, or pick another weight under Armor weight in the module settings.";

        /// <summary>Hides the account tabs behind one message (no API access, loading, ...); Guides stays as it is.</summary>
        private void ShowMessage(string text)
        {
            for (var i = 0; i < AccountTabs; i++)
            {
                _bodies[i].Visible = false;
                _notes[i].Text = text;
                _notes[i].Visible = true;
            }
            _menuItems[0].Text = TabNames[0];
            _menuItems[0].TextColor = Theme.Text;
        }

        /// <summary>Puts a finished model on every tab (UI thread).</summary>
        private void ShowModel(TrackerModel model)
        {
            for (var i = 0; i < AccountTabs; i++)
            {
                _notes[i].Visible = false;
                _bodies[i].Visible = true;
            }
            _today.Show(model, Today.Rows(model));
            _timegates.Show(model);
            _materials.Show(model);
            _pieces.Show(model);
            _mapGifts.Show(model);
            _history.Show(model);
        }

        protected override Task LoadAsync()
        {
            _req = LoadReq(_weight.Value);
            var dir = DirectoriesManager.GetFullDirectoryPath("obsidian-tracker");
            _statePath = Path.Combine(dir, "state.json");
            _cachePath = Path.Combine(dir, "cache.json");
            _state = StateStore.Load(_statePath);

            _window = new StandardWindow(
                AsyncTexture2D.FromAssetId(155985),
                new Rectangle(40, 26, 913, 691),    // regions are in texture pixels;
                new Rectangle(70, 71, 839, 605),    // the window size below stretches the texture to fit
                new Point(1180, 920))
            {
                Parent = GameService.Graphics.SpriteScreen,
                Title = "Obsidian Armor Tracker",
                Subtitle = "Today",
                Location = new Point(300, 300),
                SavesPosition = true,
                Id = "arkhett.obsidiantracker.MainWindow"
            };

            // Obsidian tint: a dark violet-black glass sheet over the stone window texture, behind everything else.
            new Panel { Parent = _window, Location = new Point(-8, -8), Size = _window.ContentRegion.Size + new Point(16, 16), BackgroundColor = Theme.Shade };
            var guideBook = LoadGuides();
            BuildNav(guideBook);

            // One panel per tab right of the menu: a big title, then the tab's own body. Only the selected panel is visible.
            var cw = _window.ContentRegion.Width - NavW - NavGap;
            var ch = _window.ContentRegion.Height;
            var bodies = new List<Panel>();
            for (var i = 0; i < TabNames.Length; i++)
            {
                var page = new Panel { Parent = _window, Location = new Point(NavW + NavGap, 0), Size = new Point(cw, ch) };
                new Heading(TabNames[i], cw - 10, Theme.TitleFont) { Parent = page, Color = Theme.TitleC };
                bodies.Add(new Panel { Parent = page, Location = new Point(0, TitleH), Size = new Point(cw, ch - TitleH) });
                _tabPanels.Add(page);
                if (i >= AccountTabs) continue;
                _bodies.Add(bodies[i]);
                _notes.Add(new Label
                {
                    Parent = page, Location = new Point(10, TitleH + 10), Width = cw - 30, AutoSizeHeight = true, WrapText = true,
                    TextColor = Theme.Text, Visible = false, Text = ""
                });
            }
            _today = new TodayView(bodies[0], OnTick, NotifyOn, OnNotify);
            _timegates = new TimegateView(bodies[1]);
            _materials = new MaterialsView(bodies[2]);
            _pieces = new PiecesView(bodies[3]);
            _mapGifts = new MapGiftsView(bodies[4]);
            _history = new HistoryView(bodies[5]);
            _guides = new GuidesView(bodies[6], guideBook, path => ContentsManager.GetTexture(path));
            ItemUi.HasGuide = key => guideBook?.ForMaterial(key, out _) != null;
            ItemUi.OpenGuide = key => OpenGuide(guideBook, key);
            SelectTab(0);
            _menuItems[0].Select();
            ShowMessage("Waiting for API access...");
            _weight.SettingChanged += OnWeightChanged;

            _cornerIcon = new CornerIcon
            {
                Icon = ContentsManager.GetTexture("icon.png"),
                BasicTooltipText = "Obsidian Armor Tracker",
                Priority = 1938457021,
                Parent = GameService.Graphics.SpriteScreen
            };
            _cornerIcon.Click += OnCornerIconClick;

            Gw2ApiManager.SubtokenUpdated += OnSubtokenUpdated;
            // The subtoken may already exist before we subscribe, so start one refresh now (not awaited: load stays fast).
            StartRefresh();
            return Task.CompletedTask;
        }

        /// <summary>
        /// The left column: a bordered menu (icon + name per tab, Guides with one sub-item per topic group),
        /// and under it the reset timers, "updated" time and the Update button with a spinner while it runs.
        /// </summary>
        private void BuildNav(GuideBook book)
        {
            var ch = _window.ContentRegion.Height;
            var nav = new Panel
            {
                Parent = _window, Location = new Point(0, 0), Size = new Point(NavW, ch - FooterH),
                ShowBorder = true, Title = "Legendary Obsidian", CanScroll = true,
            };
            var menu = new Menu { Parent = nav, Size = nav.ContentRegion.Size, MenuItemHeight = 40, CanSelect = true };
            for (var i = 0; i < TabNames.Length; i++)
                _menuItems.Add(new MenuItem(TabNames[i], GameService.Content.GetRenderServiceTexture(TabIcons[i])) { Parent = menu });
            if (book != null)
            {
                var guides = _menuItems[TabNames.Length - 1];
                foreach (var g in book.Topics.Select(t => t.Group).Where(g => !string.IsNullOrEmpty(g)).Distinct())
                    new MenuItem(g) { Parent = guides };
                guides.Collapse();
            }
            menu.ItemSelected += OnMenuSelected;

            var foot = new FlowPanel
            {
                Parent = _window, Location = new Point(0, ch - FooterH + 8), Size = new Point(NavW, FooterH - 8),
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 6), OuterControlPadding = new Vector2(8, 4),
            };
            _resets = new Label { Parent = foot, Width = NavW - 16, AutoSizeHeight = true, WrapText = true, Font = Theme.SmallFont, TextColor = Theme.Muted, Text = "" };
            _updated = new Label { Parent = foot, Width = NavW - 16, AutoSizeHeight = true, WrapText = true, Font = Theme.SmallFont, TextColor = Theme.Muted, Text = "Not read yet" };
            var line = new FlowPanel { Parent = foot, Width = NavW - 16, Height = 34, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(8, 0) };
            _refresh = new StandardButton { Text = "Update", Width = 120, Parent = line, BasicTooltipText = "Reads your account again (also every 5 minutes while this window is open). The GW2 API renews account data only every few minutes, so new progress can take that long to show." };
            _refresh.Click += OnRefreshClick;
            _spinner = new LoadingSpinner { Parent = line, Size = new Point(30, 30), Visible = false };
        }

        /// <summary>Once a second: reset timers, "updated" time, spinner, menu badges (text only, nothing rebuilt).</summary>
        private void TickNav(DateTime now)
        {
            _resets.Text = "Daily reset in " + Text.Until((Time.NextDailyReset(now) - now).TotalMilliseconds) +
                           "\nWeekly reset in " + Text.Until((Time.NextWeeklyReset(now) - now).TotalMilliseconds);
            _updated.Text = _model == null ? "Not read yet" : "Updated " + Ago(now - _dataUtc) + RenewText(now);
            _updated.BasicTooltipText = _model == null ? null : RenewTooltip(now);
            _spinner.Visible = _refreshing == 1;
            if (_model == null) return;
            var (pending, now_) = _today.Counts(now);
            var text = pending > 0 ? TabNames[0] + "  (" + pending + ")" : TabNames[0];
            if (_menuItems[0].Text != text) _menuItems[0].Text = text;
            _menuItems[0].TextColor = now_ > 0 ? Theme.Good : (pending > 0 ? Theme.Warn : Theme.Text);
        }

        protected override void Update(GameTime gameTime)
        {
            _guides?.Update();
            var msg = _pendingMessage;
            // Messages only replace the tabs while there is no model; with one, the old numbers stay (refresh failed, ...).
            if (msg != null) { _pendingMessage = null; if (_model == null) ShowMessage(msg); }
            if (_pendingFailNotice)
            {
                _pendingFailNotice = false;
                ScreenNotification.ShowNotification("Obsidian Armor Tracker: update failed, showing older data");
            }

            var model = _pendingModel;
            if (model != null)
            {
                _pendingModel = null;
                // A model of another weight can only come from a refresh that raced a weight change: drop it.
                if (model.Req.Weight != _weight.Value.ToString()) return;
                _model = model;
                var times = _pendingTimes;
                if (times != null) { _dataUtc = times.DataUtc; _renewals = times.Renewals; }
                ShowModel(model);
            }

            var now = DateTime.UtcNow;
            if ((now - _lastSecond).TotalSeconds < 1) return;
            _lastSecond = now;
            _today.Tick(now);
            _notifier.Tick(_req?.Today, NotifyOn, now);
            TickNav(now);

            // After the daily reset the model's day is stale until a refresh succeeds; retry once a minute, not every second.
            var newDay = _model != null && Time.UtcDay(now) != _model.Day && now - _lastRefreshUtc > DayRetry;
            if (newDay || (_window.Visible && now - _lastRefreshUtc > AutoRefresh)) StartRefresh();
        }

        private void OnCornerIconClick(object sender, MouseEventArgs e) => _window.ToggleWindow();

        private void OnRefreshClick(object sender, MouseEventArgs e) => StartRefresh();

        private void OnSubtokenUpdated(object sender, ValueEventArgs<IEnumerable<TokenPermission>> e) => StartRefresh();

        /// <summary>
        /// Runs one refresh on a worker thread unless one is already running. With <paramref name="rerun"/> (weight change),
        /// a running refresh starts another one as soon as it ends instead of the change waiting for the next auto refresh.
        /// </summary>
        private void StartRefresh(bool rerun = false)
        {
            if (_unloaded) return;
            if (rerun) Interlocked.Exchange(ref _rerun, 1);
            if (Interlocked.CompareExchange(ref _refreshing, 1, 0) != 0) return;
            Interlocked.Exchange(ref _rerun, 0);
            // Set before the run so a failing API is retried at the auto-refresh pace, not every second.
            _lastRefreshUtc = DateTime.UtcNow;
            Task.Run(async () =>
            {
                try { await RefreshAsync(); }
                finally
                {
                    Interlocked.Exchange(ref _refreshing, 0);
                    if (Interlocked.Exchange(ref _rerun, 0) == 1) StartRefresh();
                }
            });
        }

        private async Task RefreshAsync()
        {
            if (!Gw2ApiManager.HasPermissions(new[] { TokenPermission.Account }))
            {
                _pendingMessage = "No API access yet. In Blish HUD settings > API Keys, add a key for the account of the character you are playing, then log in to that character.";
                return;
            }
            if (!Gw2ApiManager.HasPermissions(Needed))
            {
                _pendingMessage = "The API key lacks a permission. Create a key with account, characters, inventories, progression, unlocks and wallet, then allow them for this module.";
                return;
            }

            var gen = Volatile.Read(ref _weightGen);
            var req = _req;
            if (req == null)
            {
                _pendingMessage = MissingText(_weight.Value);
                return;
            }

            try
            {
                if (_model == null) _pendingMessage = "Reading your account for " + req.Weight.ToLowerInvariant() + " armor...";
                var cache = StaticCache.Load(_cachePath, DateTime.UtcNow);
                var snap = await new AccountReader(Gw2ApiManager.Gw2ApiClient, cache).ReadAsync(req);
                if (_unloaded) return;
                cache.Save();

                TrackerModel model;
                lock (_stateLock)
                {
                    model = Tracker.Build(req, snap.Account, snap.Catalog, snap.Plan, _state, DateTime.UtcNow, TimeZoneInfo.Local, 0);
                    StateStore.Save(_statePath, _state);
                }
                _lastRefreshUtc = DateTime.UtcNow;
                // The weight changed while this ran: its model is for the old weight, and the rerun will read the new one.
                if (gen != Volatile.Read(ref _weightGen)) return;
                _pendingTimes = snap;
                _pendingModel = model;
            }
            catch (UnauthorizedAccessException ex)
            {
                // Security software can block writes to the module folder; Blish tells the user how to allow it.
                Logger.Warn(ex, "Could not save cache.json or state.json.");
                Blish_HUD.Debug.Contingency.NotifyFileSaveAccessDenied(_statePath, "saving the tracker's progress");
                _pendingMessage = "Could not save to the module folder: it is blocked (see the Blish HUD message).";
            }
            catch (Exception ex)
            {
                // Warn, not Error: API outages must not reach Blish's error reporting.
                Logger.Warn(ex, "Update failed.");
                _pendingMessage = ex is Gw2Sharp.WebApi.Exceptions.TooManyRequestsException
                    ? "The GW2 API is busy. Try Update in a minute."
                    : "Could not read the GW2 API. Try Update in a minute.";
                if (_model != null) _pendingFailNotice = true;
            }
        }

        /// <summary>Done/Skip pressed: store the tick and redraw from the current model, no API call.</summary>
        private void OnTick(string taskId, string value)
        {
            if (_model == null) return;
            lock (_stateLock)
            {
                _state.SetTick(_model.Day, taskId, value);
                _model.Ticks = _state.TicksFor(_model.Day);
                SaveState();
            }
            _today.Show(_model, Today.Rows(_model));
        }

        /// <summary>Notification ON/OFF pressed: store it and redraw; <see cref="EventNotifier"/> reads it on the next second.</summary>
        private void OnNotify(string taskId, bool on)
        {
            lock (_stateLock)
            {
                _state.SetNotify(taskId, on);
                SaveState();
            }
            if (_model != null) _today.Show(_model, Today.Rows(_model));
        }

        // Read on the UI thread without the lock: only the UI thread changes Notify.
        private bool NotifyOn(string taskId) => _state?.Notify != null && _state.Notify.Contains(taskId);

        /// <summary>Saves state.json; call under <see cref="_stateLock"/>.</summary>
        private void SaveState()
        {
            try { StateStore.Save(_statePath, _state); }
            catch (UnauthorizedAccessException ex)
            {
                Logger.Warn(ex, "Could not save state.json.");
                Blish_HUD.Debug.Contingency.NotifyFileSaveAccessDenied(_statePath, "saving the tracker's progress");
            }
            catch (Exception ex) { Logger.Warn(ex, "Could not save state.json."); }
        }

        /// <summary>
        /// Most account parts are read live on every update; a few the API renews only every few minutes, and Blish HUD keeps
        /// those answers until then. The footer names the soonest one, the tooltip lists them all.
        /// </summary>
        private string RenewText(DateTime now)
        {
            if (_renewals.Count == 0) return "";
            var text = "\n" + RenewLine(_renewals[0], now);
            // Meta tasks on Today are done once their chest is in the map chests list, which the API renews far less often.
            var chests = _renewals.FirstOrDefault(r => r.Name.Contains("Map chests"));
            if (chests != null && chests != _renewals[0])
                text += "\nMap and meta chests renew every " + Math.Max(1, (int)Math.Round(chests.Every.TotalMinutes)) +
                        " min, so Today can take a while to show them as done";
            return text;
        }

        private string RenewTooltip(DateTime now) =>
            _renewals.Count == 0 ? "Everything is read live on every update."
                : "Read live on every update, except:\n" + string.Join("\n", _renewals.Select(r => RenewLine(r, now)));

        private static string RenewLine(Renewal r, DateTime now)
        {
            var left = r.NextUtc - now;
            var next = left <= TimeSpan.Zero ? "new data is out" : left.TotalSeconds < 60 ? "next in less than a minute" : "next in about " + (int)Math.Ceiling(left.TotalMinutes) + " min";
            return r.Name + ": the API renews it every " + Math.Max(1, (int)Math.Round(r.Every.TotalMinutes)) + " min, " + next;
        }

        private static string Ago(TimeSpan t) =>
            t.TotalMinutes < 1 ? "just now" : t.TotalMinutes < 60 ? (int)t.TotalMinutes + " min ago" : (int)t.TotalHours + " h ago";

        protected override void Unload()
        {
            _unloaded = true;
            Gw2ApiManager.SubtokenUpdated -= OnSubtokenUpdated;
            if (_cornerIcon != null) _cornerIcon.Click -= OnCornerIconClick;
            if (_refresh != null) _refresh.Click -= OnRefreshClick;
            if (_weight != null) _weight.SettingChanged -= OnWeightChanged;
            _today?.Dispose();
            _timegates?.Dispose();
            _materials?.Dispose();
            _pieces?.Dispose();
            _mapGifts?.Dispose();
            _history?.Dispose();
            _guides?.Dispose();
            ItemUi.HasGuide = key => false;   // static hooks: drop this instance's window
            ItemUi.OpenGuide = key => { };
            _cornerIcon?.Dispose();
            _window?.Dispose();
        }
    }
}
