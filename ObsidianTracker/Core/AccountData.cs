using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ObsidianTracker.Core
{
    /// <summary>Everything read from the player's account in one refresh.</summary>
    public class AccountData
    {
        public Dictionary<int, long> Wallet = new Dictionary<int, long>();
        /// <summary>Item counts summed over material storage, bank, shared slots and every character's bags.</summary>
        public Dictionary<int, long> Items = new Dictionary<int, long>();
        /// <summary>The same counts split by place: "Material storage", "Bank", "Shared slots" or a character name.</summary>
        public Dictionary<int, Dictionary<string, long>> Where = new Dictionary<int, Dictionary<string, long>>();
        /// <summary>Highest rating per crafting discipline over all characters.</summary>
        public Dictionary<string, int> Crafting = new Dictionary<string, int>();
        public Dictionary<int, int> Masteries = new Dictionary<int, int>();
        public List<MasteryTotal> MasteryTotals = new List<MasteryTotal>();
        public List<int> ArmoryIds = new List<int>();
        public List<string> MapChests = new List<string>();

        public void AddItem(int id, long count, string place = null)
        {
            if (id == 0) return;
            Items[id] = Items.Get(id) + count;
            if (place == null || count <= 0) return;
            if (!Where.TryGetValue(id, out var at)) Where[id] = at = new Dictionary<string, long>();
            at[place] = at.Get(place) + count;
        }

        public void AddCrafting(string discipline, int rating) => Crafting[discipline] = Math.Max(Crafting.Get(discipline), rating);

        /// <summary>Builds the account from raw API answers keyed by path, e.g. "/v2/account/wallet".</summary>
        public static AccountData FromRaw(IDictionary<string, JToken> r)
        {
            JToken Of(string path) => r.TryGetValue(path, out var t) && t != null && t.Type != JTokenType.Null ? t : null;
            var acc = new AccountData();
            foreach (var w in Of("/v2/account/wallet") ?? new JArray()) acc.Wallet[(int)w["id"]] = (long)w["value"];
            foreach (var m in Of("/v2/account/materials") ?? new JArray()) acc.AddItem((int)m["id"], (long?)m["count"] ?? 0, "Material storage");
            foreach (var s in Of("/v2/account/bank") ?? new JArray()) AddSlot(acc, s, "Bank");
            foreach (var s in Of("/v2/account/inventory") ?? new JArray()) AddSlot(acc, s, "Shared slots");
            foreach (var c in Of("/v2/characters") ?? new JArray())
            {
                var name = (string)c["name"] ?? "Character";
                foreach (var b in c["bags"] ?? new JArray())
                    if (b.Type != JTokenType.Null) foreach (var s in b["inventory"] ?? new JArray()) AddSlot(acc, s, name);
                foreach (var cr in c["crafting"] ?? new JArray()) acc.AddCrafting((string)cr["discipline"], (int?)cr["rating"] ?? 0);
            }
            foreach (var m in Of("/v2/account/masteries") ?? new JArray()) acc.Masteries[(int)m["id"]] = (int?)m["level"] ?? 0;
            foreach (var t in Of("/v2/account/mastery/points")?["totals"] ?? new JArray())
                acc.MasteryTotals.Add(new MasteryTotal { Region = (string)t["region"], Earned = (int?)t["earned"] ?? 0, Spent = (int?)t["spent"] ?? 0 });
            foreach (var a in Of("/v2/account/legendaryarmory") ?? new JArray()) acc.ArmoryIds.Add((int)a["id"]);
            foreach (var c in Of("/v2/account/mapchests") ?? new JArray()) acc.MapChests.Add((string)c);
            return acc;
        }

        private static void AddSlot(AccountData acc, JToken s, string place)
        {
            if (s == null || s.Type == JTokenType.Null) return;
            acc.AddItem((int)s["id"], (long?)s["count"] ?? 1, place);
        }
    }

    public class MasteryTotal { public string Region; public int Earned, Spent; }

    /// <summary>Game data looked up for one refresh: achievements, items and trading post prices.</summary>
    public class Catalog
    {
        public List<AchCategory> Categories = new List<AchCategory>();
        public Dictionary<int, AchDef> AchDefs = new Dictionary<int, AchDef>();
        public Dictionary<int, AchProgress> AchProgress = new Dictionary<int, AchProgress>();
        public Dictionary<int, ItemInfo> Items = new Dictionary<int, ItemInfo>();
        public Dictionary<int, Price> Prices = new Dictionary<int, Price>();
        /// <summary>Icon URL per wallet currency id.</summary>
        public Dictionary<int, string> CurrencyIcons = new Dictionary<int, string>();

        /// <summary>Builds the catalog from raw API answers; list endpoints may be arrays or id-keyed objects.</summary>
        public static Catalog FromRaw(IDictionary<string, JToken> r)
        {
            IEnumerable<JToken> All(string path)
            {
                if (!r.TryGetValue(path, out var t) || t == null) return Enumerable.Empty<JToken>();
                return t is JObject o ? o.Properties().Select(p => p.Value) : (IEnumerable<JToken>)t;
            }
            var c = new Catalog();
            foreach (var x in All("/v2/achievements/categories"))
                c.Categories.Add(new AchCategory
                {
                    Id = (int)x["id"], Name = (string)x["name"] ?? "",
                    AchievementIds = (x["achievements"] ?? new JArray()).Select(a => a.Type == JTokenType.Object ? (int)a["id"] : (int)a).ToList()
                });
            foreach (var x in All("/v2/achievements"))
            {
                var tiers = x["tiers"] as JArray;
                c.AchDefs[(int)x["id"]] = new AchDef
                {
                    Id = (int)x["id"], Name = (string)x["name"],
                    Flags = (x["flags"] ?? new JArray()).Select(f => (string)f).ToList(),
                    LastTierCount = tiers != null && tiers.Count > 0 ? (int?)tiers[tiers.Count - 1]["count"] : null
                };
            }
            foreach (var x in All("/v2/account/achievements"))
                c.AchProgress[(int)x["id"]] = new AchProgress
                {
                    Current = (long?)x["current"] ?? 0, Max = (long?)x["max"], Done = (bool?)x["done"] ?? false, Repeated = (int?)x["repeated"] ?? 0
                };
            foreach (var x in All("/v2/items"))
                c.Items[(int)x["id"]] = new ItemInfo
                {
                    Id = (int)x["id"], Name = (string)x["name"], WeightClass = (string)x["details"]?["weight_class"],
                    Icon = (string)x["icon"], Rarity = (string)x["rarity"], ChatLink = (string)x["chat_link"],
                };
            foreach (var x in All("/v2/commerce/prices"))
                c.Prices[(int)x["id"]] = new Price { Buy = (long?)x["buys"]?["unit_price"], Sell = (long?)x["sells"]?["unit_price"] };
            foreach (var x in All("/v2/currencies"))
                c.CurrencyIcons[(int)x["id"]] = (string)x["icon"];
            return c;
        }
    }

    public class AchCategory { public int Id; public string Name; public List<int> AchievementIds = new List<int>(); }
    public class AchDef { public int Id; public string Name; public List<string> Flags = new List<string>(); public int? LastTierCount; }
    public class AchProgress { public long Current; public long? Max; public bool Done; public int Repeated; }
    public class ItemInfo { public int Id; public string Name, WeightClass, Icon, Rarity, ChatLink; }
    public class Price { public long? Buy, Sell; }

    internal static class DictExt
    {
        public static TV Get<TK, TV>(this IDictionary<TK, TV> d, TK key, TV dflt = default(TV)) =>
            key != null && d.TryGetValue(key, out var v) ? v : dflt;
    }
}
