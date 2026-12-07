using System;
using System.Collections.Generic;
using System.Linq;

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
