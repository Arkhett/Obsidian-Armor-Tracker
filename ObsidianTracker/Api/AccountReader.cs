using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Gw2Sharp.WebApi;
using Gw2Sharp.WebApi.Exceptions;
using Gw2Sharp.WebApi.Http;
using Gw2Sharp.WebApi.V2;
using CommercePrices = Gw2Sharp.WebApi.V2.Models.CommercePrices;
using Newtonsoft.Json;
using ObsidianTracker.Core;

namespace ObsidianTracker.Api
{
    /// <summary>What one refresh read: the account, the game data around it and the resolved achievement plan.</summary>
    internal sealed class AccountSnapshot
    {
        public AccountData Account;
        public Catalog Catalog;
        public AchievementPlan Plan;
        /// <summary>When the API made the newest account answer: the time of this update for the parts that are read live.</summary>
        public DateTime DataUtc;
        /// <summary>The parts the API renews only every few minutes, soonest first; an update before Next shows the same numbers.</summary>
        public List<Renewal> Renewals = new List<Renewal>();
    }

    /// <summary>One cached part of the account: how often the API renews it (Cache-Control max-age) and when next (Expires).</summary>
    internal sealed class Renewal
    {
        public string Name;
        public TimeSpan Every;
        public DateTime NextUtc;
    }

    /// <summary>
    /// Reads everything a refresh needs through the Gw2Sharp client Blish HUD gives the module, in this order:
    /// account endpoints, achievement categories -> plan -> definitions -> weeklies -> progress, then item names and prices.
    /// Achievement categories, definitions, currencies and item details rarely change, so they come from <see cref="StaticCache"/>.
    /// </summary>
    internal sealed class AccountReader
    {
        private static readonly Blish_HUD.Logger Logger = Blish_HUD.Logger.GetLogger<AccountReader>();
        private readonly IGw2WebApiClient _api;
        private readonly StaticCache _cache;

        public AccountReader(IGw2WebApiClient api, StaticCache cache) { _api = api; _cache = cache; }

        public async Task<AccountSnapshot> ReadAsync(Req req)
        {
            var v2 = _api.V2;
            var wallet = v2.Account.Wallet.GetAsync();
            var materials = v2.Account.Materials.GetAsync();
            var bank = v2.Account.Bank.GetAsync();
            var shared = v2.Account.Inventory.GetAsync();
            var characters = v2.Characters.AllAsync();
            var masteries = v2.Account.Masteries.GetAsync();
            var points = v2.Account.Mastery.Points.GetAsync();
            var armory = v2.Account.LegendaryArmory.GetAsync();
            var chests = v2.Account.MapChests.GetAsync();
            var categories = _cache.Categories != null ? Task.FromResult(_cache.Categories) : AllCategoriesAsync();
            await Task.WhenAll(wallet, materials, bank, shared, characters, masteries, points, armory, chests, categories);

            var acc = new AccountData();
            Gw2Map.AddWallet(acc, wallet.Result);
            Gw2Map.AddMaterials(acc, materials.Result);
            Gw2Map.AddSlots(acc, bank.Result, "Bank");
            Gw2Map.AddSlots(acc, shared.Result, "Shared slots");
            Gw2Map.AddCharacters(acc, characters.Result);
            Gw2Map.AddMasteries(acc, masteries.Result, points.Result);
            acc.ArmoryIds.AddRange(armory.Result.Select(a => a.Id));
            acc.MapChests.AddRange(chests.Result);

            _cache.Categories = categories.Result;
            var cat = new Catalog { Categories = _cache.Categories };
            var plan = AchievementPlan.From(req, cat.Categories);

            cat.AchDefs = await CachedManyAsync(plan.DefinitionIds, _cache.Achievements, _cache.NoAchievement, a => a.Id,
                async ids => (await v2.Achievements.ManyAsync(ids).ConfigureAwait(false)).Select(Gw2Map.Achievement)).ConfigureAwait(false);
            plan.ResolveWeeklies(cat.AchDefs);

            var progressIds = new HashSet<int>(plan.ProgressIds);
            var progress = v2.Account.Achievements.GetAsync();
            var items = CachedManyAsync(Tracker.ItemIdsToFetch(req, acc), _cache.Items, _cache.NoItem, i => i.Id,
                async ids => (await v2.Items.ManyAsync(ids).ConfigureAwait(false)).Select(Gw2Map.Item));
            var prices = KnownManyAsync<CommercePrices>(Tracker.PriceIds(req), _cache.NoPrice, p => p.Id,
                async ids => await v2.Commerce.Prices.ManyAsync(ids).ConfigureAwait(false));
            var currencies = _cache.CurrencyIcons != null ? Task.FromResult(_cache.CurrencyIcons) : CurrencyIconsAsync();
            await Task.WhenAll(progress, items, prices, currencies).ConfigureAwait(false);

            foreach (var p in progress.Result.Where(p => progressIds.Contains(p.Id))) cat.AchProgress[p.Id] = Gw2Map.Progress(p);
            cat.Items = items.Result;
            foreach (var p in prices.Result) cat.Prices[p.Id] = Gw2Map.Price(p);
            _cache.CurrencyIcons = currencies.Result;
            cat.CurrencyIcons = _cache.CurrencyIcons;

            // Each endpoint has its own cache time (Cache-Control max-age): most are read live on every update,
            // a few (characters, legendary armory, map chests) are renewed by the API only every few minutes.
            var now = DateTime.UtcNow;
            var answers = new (string Name, IApiV2Object Answer)[]
            {
                ("Wallet", wallet.Result), ("Material storage", materials.Result), ("Bank", bank.Result),
                ("Shared slots", shared.Result), ("Character bags and crafting", characters.Result), ("Masteries", masteries.Result),
                ("Mastery points", points.Result), ("Legendary armory", armory.Result),
                ("Map chests", chests.Result), ("Achievements", progress.Result),
            };
            var snap = new AccountSnapshot { Account = acc, Catalog = cat, Plan = plan, DataUtc = now };
            var dates = new List<DateTime>();
            var cached = new List<(string Name, TimeSpan Every, DateTime Next)>();
            foreach (var (name, answer) in answers)
            {
                var i = answer?.HttpResponseInfo;
                if (i == null) continue;
                Logger.Debug("{Name}: {State}, made {Date:u}, max-age {MaxAge}, expires {Expires:u}", name, i.CacheState, i.Date, i.CacheMaxAge, i.Expires);
                if (i.Date != default(DateTimeOffset)) dates.Add(i.Date.UtcDateTime);
                if (i.CacheMaxAge is TimeSpan every && every > TimeSpan.Zero)
                    cached.Add((name, every, i.Expires?.UtcDateTime ?? now));
            }
            if (dates.Count > 0) snap.DataUtc = Min(dates.Max(), now);
            snap.Renewals = cached.GroupBy(c => c.Every).OrderBy(g => g.Key)
                .Select(g => new Renewal { Name = string.Join(", ", g.Select(c => c.Name)), Every = g.Key, NextUtc = g.Min(c => c.Next) })
                .ToList();
            return snap;
        }

        private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

        private async Task<List<AchCategory>> AllCategoriesAsync() =>
            (await _api.V2.Achievements.Categories.AllAsync().ConfigureAwait(false)).Select(Gw2Map.Category).ToList();

        private async Task<Dictionary<int, string>> CurrencyIconsAsync() =>
            (await _api.V2.Currencies.AllAsync().ConfigureAwait(false)).ToDictionary(c => c.Id, c => Gw2Map.Url(c.Icon));

        /// <summary>Entries for <paramref name="ids"/>, fetching only the ones missing from <paramref name="store"/>.</summary>
        private static async Task<Dictionary<int, T>> CachedManyAsync<T>(IEnumerable<int> ids, Dictionary<int, T> store, HashSet<int> unknown,
            Func<T, int> idOf, Func<List<int>, Task<IEnumerable<T>>> fetch)
        {
            var want = ids.Distinct().ToList();
            foreach (var x in await KnownManyAsync(want.Where(id => !store.ContainsKey(id)), unknown, idOf, fetch).ConfigureAwait(false))
                store[idOf(x)] = x;
            return want.Where(store.ContainsKey).ToDictionary(id => id, id => store[id]);
        }

        /// <summary>
        /// Entries for <paramref name="ids"/> the API knows. Ids it does not return (removed items, items not on the trading post)
        /// go into <paramref name="unknown"/> and are not asked again until the cache expires.
        /// Gw2Sharp asks the API only for ids it has not cached; when those are all unknown the API answers 404
        /// "all ids provided are invalid" and the whole call fails, cached entries included. Then each id is asked alone.
        /// </summary>
        private static async Task<List<T>> KnownManyAsync<T>(IEnumerable<int> ids, HashSet<int> unknown, Func<T, int> idOf,
            Func<List<int>, Task<IEnumerable<T>>> fetch)
        {
            var ask = ids.Distinct().Where(id => !unknown.Contains(id)).ToList();
            var got = new List<T>();
            if (ask.Count == 0) return got;
            try { got.AddRange(await fetch(ask).ConfigureAwait(false)); }
            catch (NotFoundException ex) when (AllInvalid(ex))
            {
                foreach (var id in ask)
                {
                    try { got.AddRange(await fetch(new List<int> { id }).ConfigureAwait(false)); }
                    catch (NotFoundException one) when (AllInvalid(one)) { }
                }
            }
            var found = new HashSet<int>(got.Select(idOf));
            unknown.UnionWith(ask.Where(id => !found.Contains(id)));
            return got;
        }

        /// <summary>A 404 for unknown ids, not an API failure (those can be 404s too).</summary>
        private static bool AllInvalid(NotFoundException ex) =>
            ex.Message?.IndexOf("all ids provided are invalid", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>
    /// Achievement categories, achievement definitions, currency icons and item details kept on disk (cache.json), dropped after
    /// three days so renamed or rebalanced entries come back fresh.
    /// </summary>
    internal sealed class StaticCache
    {
        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(3);
        /// <summary>Bumped when the stored shape changes; a cache.json of another version is dropped.</summary>
        private const int CurrentVersion = 2;

        public int Version;
        public long Created;
        public List<AchCategory> Categories;
        public Dictionary<int, string> CurrencyIcons;
        public Dictionary<int, AchDef> Achievements = new Dictionary<int, AchDef>();
        public Dictionary<int, ItemInfo> Items = new Dictionary<int, ItemInfo>();
        /// <summary>Ids the API did not return, so they are not asked again.</summary>
        public HashSet<int> NoAchievement = new HashSet<int>(), NoItem = new HashSet<int>(), NoPrice = new HashSet<int>();

        [JsonIgnore] private string _path;

        public static StaticCache Load(string path, DateTime nowUtc)
        {
            StaticCache c = null;
            try { if (File.Exists(path)) c = JsonConvert.DeserializeObject<StaticCache>(File.ReadAllText(path)); }
            catch (Exception) { c = null; } // a broken cache is only a slower refresh
            if (c == null || c.Version != CurrentVersion || nowUtc - Time.FromUnixMs(c.Created) > MaxAge)
                c = new StaticCache { Version = CurrentVersion, Created = Time.ToUnixMs(nowUtc) };
            c._path = path;
            return c;
        }

        public void Save() => StateStore.WriteAtomic(_path, JsonConvert.SerializeObject(this));
    }
}
