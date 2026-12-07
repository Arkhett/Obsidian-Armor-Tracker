using System.Collections.Generic;
using System.Linq;
using Gw2Sharp.WebApi;
using Gw2Sharp.WebApi.V2.Models;
using ObsidianTracker.Core;

namespace ObsidianTracker.Api
{
    /// <summary>
    /// Turns Gw2Sharp models into Core's own types. Enums and flags keep the API's own strings (RawValue),
    /// so Core compares the same text as before ("Light", "Weekly", "Armorsmith").
    /// </summary>
    internal static class Gw2Map
    {
        public static void AddWallet(AccountData acc, IEnumerable<AccountCurrency> wallet)
        {
            foreach (var w in wallet ?? Enumerable.Empty<AccountCurrency>()) acc.Wallet[w.Id] = w.Value;
        }

        public static void AddMaterials(AccountData acc, IEnumerable<AccountMaterial> materials)
        {
            foreach (var m in materials ?? Enumerable.Empty<AccountMaterial>()) acc.AddItem(m.Id, m.Count, "Material storage");
        }

        /// <summary>Bank, shared slots and bags: empty slots are null.</summary>
        public static void AddSlots(AccountData acc, IEnumerable<AccountItem> slots, string place)
        {
            foreach (var s in slots ?? Enumerable.Empty<AccountItem>())
                if (s != null) acc.AddItem(s.Id, s.Count, place);
        }

        public static void AddCharacters(AccountData acc, IEnumerable<Character> characters)
        {
            foreach (var c in characters ?? Enumerable.Empty<Character>())
            {
                var name = c.Name ?? "Character";
                foreach (var b in c.Bags ?? Enumerable.Empty<CharacterInventoryBag>())
                    if (b != null) AddSlots(acc, b.Inventory, name);
                foreach (var cr in c.Crafting ?? Enumerable.Empty<CharacterCraftingDiscipline>())
                    acc.AddCrafting(cr.Discipline?.RawValue, cr.Rating);
            }
        }

        public static void AddMasteries(AccountData acc, IEnumerable<AccountMastery> masteries, AccountMasteryPoints points)
        {
            foreach (var m in masteries ?? Enumerable.Empty<AccountMastery>()) acc.Masteries[m.Id] = m.Level;
            foreach (var t in points?.Totals ?? Enumerable.Empty<AccountMasteryPointsRegion>())
                acc.MasteryTotals.Add(new MasteryTotal { Region = t.Region, Earned = t.Earned, Spent = t.Spent });
        }

        public static AchCategory Category(AchievementCategory x) => new AchCategory
        {
            Id = x.Id, Name = x.Name ?? "",
            AchievementIds = (x.Achievements ?? Enumerable.Empty<int>()).ToList(),
        };

        public static AchDef Achievement(Achievement x) => new AchDef
        {
            Id = x.Id, Name = x.Name,
            Flags = x.Flags?.List.Select(f => f.RawValue).ToList() ?? new List<string>(),
            LastTierCount = x.Tiers != null && x.Tiers.Count > 0 ? (int?)x.Tiers[x.Tiers.Count - 1].Count : null,
        };

        public static AchProgress Progress(AccountAchievement x) => new AchProgress
        {
            Current = x.Current, Max = x.Max, Done = x.Done, Repeated = x.Repeated ?? 0,
        };

        public static ItemInfo Item(Item x) => new ItemInfo
        {
            Id = x.Id, Name = x.Name, WeightClass = (x as ItemArmor)?.Details?.WeightClass?.RawValue,
            Icon = Url(x.Icon), Rarity = x.Rarity?.RawValue, ChatLink = x.ChatLink,
        };

        public static Price Price(CommercePrices x) => new Price { Buy = x.Buys?.UnitPrice, Sell = x.Sells?.UnitPrice };

        public static string Url(RenderUrl u) => u.Url?.AbsoluteUri;
    }
}
