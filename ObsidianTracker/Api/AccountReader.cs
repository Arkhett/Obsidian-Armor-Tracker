using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ObsidianTracker.Core;

namespace ObsidianTracker.Api
{
    /// <summary>What one refresh read: the account, the game data around it and the resolved achievement plan.</summary>
    internal sealed class AccountSnapshot
    {
        public AccountData Account;
        public Catalog Catalog;
        public AchievementPlan Plan;
    }

    /// <summary>
    /// Reads everything a refresh needs, in this order: account endpoints, achievement categories -> plan ->
    /// definitions -> weeklies -> progress, then item names and prices.
    /// Achievement categories, definitions and item names rarely change, so they come from <see cref="StaticCache"/>.
    /// </summary>
    internal sealed class AccountReader
    {
        private static readonly string[] AccountPaths =
        {
            "/v2/account/wallet", "/v2/account/materials", "/v2/account/bank", "/v2/account/inventory",
            "/v2/characters?ids=all", "/v2/account/masteries", "/v2/account/mastery/points",
            "/v2/account/legendaryarmory", "/v2/account/mapchests",
        };

        private readonly ApiClient _api;
        private readonly StaticCache _cache;

        public AccountReader(ApiClient api, StaticCache cache) { _api = api; _cache = cache; }

        public async Task<AccountSnapshot> ReadAsync(Req req)
        {
            var raw = new Dictionary<string, JToken>();

            var accountCalls = AccountPaths.Select(p => _api.GetAsync(p)).ToList();
            var categoriesCall = _cache.Categories != null ? Task.FromResult<JToken>(_cache.Categories) : _api.GetAsync("/v2/achievements/categories?ids=all", false);
            await Task.WhenAll(accountCalls.Cast<Task>().Concat(new[] { categoriesCall })).ConfigureAwait(false);
            for (var i = 0; i < AccountPaths.Length; i++) raw[AccountPaths[i].Split('?')[0]] = accountCalls[i].Result;
            _cache.Categories = categoriesCall.Result as JArray ?? new JArray();
            raw["/v2/achievements/categories"] = _cache.Categories;
            var acc = AccountData.FromRaw(raw);
            var plan = AchievementPlan.From(req, Catalog.FromRaw(raw).Categories);

            raw["/v2/achievements"] = await CachedManyAsync("/v2/achievements", plan.DefinitionIds, _cache.Achievements).ConfigureAwait(false);
            plan.ResolveWeeklies(Catalog.FromRaw(raw).AchDefs);

            var progress = _api.GetManyAsync("/v2/account/achievements", plan.ProgressIds);
            var items = CachedManyAsync("/v2/items", Tracker.ItemIdsToFetch(req, acc), _cache.Items);
            var prices = _api.GetManyAsync("/v2/commerce/prices", Tracker.PriceIds(req), false);
            var currencies = _cache.Currencies != null ? Task.FromResult<JToken>(_cache.Currencies) : _api.GetAsync("/v2/currencies?ids=all", false);
            await Task.WhenAll(progress, items, prices, currencies).ConfigureAwait(false);
            raw["/v2/account/achievements"] = progress.Result;
            raw["/v2/items"] = items.Result;
            raw["/v2/commerce/prices"] = prices.Result;
            _cache.Currencies = currencies.Result as JArray;
            raw["/v2/currencies"] = _cache.Currencies ?? new JArray();

            return new AccountSnapshot { Account = acc, Catalog = Catalog.FromRaw(raw), Plan = plan };
        }

        /// <summary>Entries for <paramref name="ids"/>, fetching only the ones missing from <paramref name="store"/>.</summary>
        private async Task<JArray> CachedManyAsync(string path, IEnumerable<int> ids, Dictionary<int, JToken> store)
        {
            var want = ids.Distinct().ToList();
            var missing = want.Where(id => !store.ContainsKey(id)).ToList();
            if (missing.Count > 0)
                foreach (var x in await _api.GetManyAsync(path, missing, false).ConfigureAwait(false))
                    store[(int)x["id"]] = x;
            return new JArray(want.Where(store.ContainsKey).Select(id => store[id]));
        }
    }

    /// <summary>
    /// Achievement categories, achievement definitions, currencies and item details kept on disk (cache.json), dropped after
    /// three days so renamed or rebalanced entries come back fresh.
    /// </summary>
    internal sealed class StaticCache
    {
        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(3);

        public long Created;
        public JArray Categories;
        public JArray Currencies;
        public Dictionary<int, JToken> Achievements = new Dictionary<int, JToken>();
        public Dictionary<int, JToken> Items = new Dictionary<int, JToken>();

        [JsonIgnore] private string _path;

        public static StaticCache Load(string path, DateTime nowUtc)
        {
            StaticCache c = null;
            try { if (File.Exists(path)) c = JsonConvert.DeserializeObject<StaticCache>(File.ReadAllText(path)); }
            catch (Exception) { c = null; } // a broken cache is only a slower refresh
            if (c == null || nowUtc - Time.FromUnixMs(c.Created) > MaxAge) c = new StaticCache { Created = Time.ToUnixMs(nowUtc) };
            c._path = path;
            return c;
        }

        public void Save() => StateStore.WriteAtomic(_path, JsonConvert.SerializeObject(this));
    }
}
