using System;
using System.Collections.Generic;
using System.Linq;

namespace ObsidianTracker.Core
{
    /// <summary>One material with the player's progress (a row of the Materials tab).</summary>
    public class MaterialRow
    {
        public Material Def;
        public string Key => Def.Key;
        public string Name => Def.Name;
        public long Need, Have, Left;
        public double Pct;
        public bool Tradable;
        /// <summary>Trading post buy order / sell listing, copper each.</summary>
        public long? Buy, Sell;
        /// <summary>Gold to buy what is left at the buy-order price (0 if untradable or done).</summary>
        public double GoldLeft;
        /// <summary>Warning when the item id in the data does not match the API's name.</summary>
        public string Check = "";
    }

    /// <summary>Progress of one achievement.</summary>
    public class AchRow
    {
        public int Id;
        public string Name, Type, Category;
        public bool Done;
        public long Current, Max;
        public int Repeated;
        public string Progress => Done ? "done" : Current + "/" + Max;
    }

    /// <summary>The computed account picture shared by every tab.</summary>
    public class TrackerModel
    {
        public Req Req;
        public AccountData Acc;
        /// <summary>Item details (icon, rarity, chat link), prices and currency icons from the same refresh.</summary>
        public Catalog Cat;
        public DateTime NowUtc;
        public TimeZoneInfo Tz;
        public string Day;
        public long ReserveGold;
        public TrackerState State;
        public IDictionary<string, string> Ticks;

        public List<MaterialRow> Mats = new List<MaterialRow>();
        public Dictionary<string, MaterialRow> ByKey = new Dictionary<string, MaterialRow>();
        public List<AchRow> Ach = new List<AchRow>();
        public List<AchRow> Weekly = new List<AchRow>();
        /// <summary>Gift and collection achievements by lower-case name and by "#id".</summary>
        public Dictionary<string, AchRow> GiftAch = new Dictionary<string, AchRow>();
        public HashSet<string> Crafted = new HashSet<string>();
        public HashSet<string> CollectionDone = new HashSet<string>();
        /// <summary>Counts of the items and currencies that "since reset" tasks watch, keyed "item:ID" / "wallet:ID".</summary>
        public Dictionary<string, long> Snapshot = new Dictionary<string, long>();
        public int AstralWardTrained, HeartOfObscureTrained;
        /// <summary>This weight's day snapshots, newest first; the first is today's (this update).</summary>
        public List<DaySnapshot> Days = new List<DaySnapshot>();
    }

    public static class Tracker
    {
        /// <summary>
        /// Computes the model from one refresh's data and records the refresh in <paramref name="state"/>.
        /// <paramref name="plan"/> must already have had <see cref="AchievementPlan.ResolveWeeklies"/> called.
        /// </summary>
        public static TrackerModel Build(Req loaded, AccountData acc, Catalog cat, AchievementPlan plan, TrackerState state,
            DateTime nowUtc, TimeZoneInfo tz, long reserveGold)
        {
            var req = loaded.Clone();
            var M = new TrackerModel { Req = req, Acc = acc, Cat = cat, NowUtc = nowUtc, Tz = tz, Day = Time.UtcDay(nowUtc), ReserveGold = reserveGold, State = state };

            // achievements
            AchRow Row(int aid, string name, string type)
            {
                var p = cat.AchProgress.Get(aid);
                var d = cat.AchDefs.Get(aid) ?? new AchDef();
                var mx = d.LastTierCount ?? 1;
                if (mx == 0) mx = 1;
                return new AchRow
                {
                    Id = aid, Name = name ?? d.Name ?? aid.ToString(), Type = type, Done = p != null && p.Done,
                    Current = p?.Current ?? 0, Max = p?.Max is long pm && pm != 0 ? pm : mx, Repeated = p?.Repeated ?? 0
                };
            }
            M.Ach = req.MasteryAchievements.Select(a => Row(a.Id, a.Name, a.Type)).OrderBy(a => a.Done ? 1 : 0).ToList();
            foreach (var aid in plan.GiftIds)
            {
                var r = Row(aid, null, "gift");
                M.GiftAch[Text.Lower(r.Name)] = r;
                M.GiftAch["#" + aid] = r;
            }
            M.Weekly = plan.WeeklyCategory.Select(kv => { var w = Row(kv.Key, null, "weekly"); w.Category = kv.Value; return w; }).ToList();

            // crafted pieces, from the legendary armory
            // Only the tracked weight counts: pieces of the other two weights are ignored.
            var armoryNames = acc.ArmoryIds.Select(id => cat.Items.Get(id)).Where(i => i != null)
                .Where(i => Text.Lower(i.Name).Contains("obsidian") && i.WeightClass == req.Weight).Select(i => Text.Lower(i.Name)).ToList();
            foreach (var p in req.Pieces)
                if ((p.ItemId != 0 && acc.ArmoryIds.Contains(p.ItemId)) ||
                    (req.SlotWords.TryGetValue(p.Slot, out var word) && armoryNames.Any(a => a.Contains(word)))) M.Crafted.Add(p.Slot);
            foreach (var s in req.ArcanumSlots)
            {
                var a = M.GiftAch.Get(Text.Lower(s.Value.Collection));
                if (a != null && a.Done) M.CollectionDone.Add(s.Key);
            }

            // material needs from the per-piece recipe
            var bomKeys = new HashSet<string>();
            var need = new Dictionary<string, long>();
            foreach (var p in req.Pieces)
            {
                foreach (var x in PieceParts(req, p, new HashSet<string>())) bomKeys.Add(x.Key);
                if (M.Crafted.Contains(p.Slot)) continue;
                foreach (var x in PieceParts(req, p, M.CollectionDone)) need[x.Key] = need.Get(x.Key) + x.Qty;
            }
            foreach (var m in req.Materials) if (bomKeys.Contains(m.Key)) m.Need = need.Get(m.Key);

            // materials: have, left, prices
            foreach (var m in req.Materials)
            {
                var h = HaveOf(acc, m.Kind, m.Id, m.Name, cat.Items);
                foreach (var p in m.Plus ?? new List<MaterialPlus>()) h += HaveOf(acc, p.Kind, p.Id, null, null) * p.Mult;
                var row = new MaterialRow { Def = m, Need = m.Need, Have = h, Left = Math.Max(0, m.Need - h) };
                var pr = m.Kind == "item" ? cat.Prices.Get(m.Id) : null;
                row.Tradable = pr != null;
                row.Buy = pr?.Buy;
                row.Sell = pr?.Sell;
                row.Pct = m.Need != 0 ? Math.Min(1, (double)h / m.Need) : 1;
                row.GoldLeft = row.Buy.HasValue && row.Buy != 0 && row.Left != 0 ? Text.Gold(row.Left * row.Buy.Value) : 0;
                if (m.Kind == "item")
                {
                    var info = cat.Items.Get(m.Id);
                    if (info?.Name == null) row.Check = "ID check: unknown id";
                    else if (Text.Lower(info.Name) != Text.Lower(m.Name)) row.Check = "ID check: API says '" + info.Name + "'";
                }
                M.Mats.Add(row);
                M.ByKey[m.Key] = row;
            }

            // since-reset baseline and history
            M.Snapshot = Snapshot(acc, req);
            state.Record(M.Day, M.Snapshot, M.Mats, Text.Gold(acc.Wallet.Get(1)), nowUtc);
            M.Ticks = state.TicksFor(M.Day);
            M.AstralWardTrained = acc.Masteries.TryGetValue(37, out var aw) ? aw + 1 : 0;
            M.HeartOfObscureTrained = acc.Masteries.TryGetValue(38, out var hoo) ? hoo + 1 : 0;

            // day snapshot for the History tab; the model keeps its own list, so the UI never reads the state while an update writes it
            state.RecordDay(History.Snapshot(M));
            M.Days = History.Days(state.Daily, req.Weight);
            return M;
        }

        /// <summary>Parts of one piece, in recipe order; the Arcanum unlock parts are dropped once that slot's collection is done.</summary>
        public static List<BomPart> PieceParts(Req req, Piece p, ICollection<string> collectionDone)
        {
            var bom = req.PieceBom;
            var parts = bom.Common.Where(x => x.Gift.StartsWith("Gift of Prosperity", StringComparison.Ordinal))
                .Concat(bom.ForType(p.Type))
                .Concat(bom.Common.Where(x => !x.Gift.StartsWith("Gift of Prosperity", StringComparison.Ordinal))).ToList();
            var unlockDone = collectionDone.Contains(p.Slot);
            var slotParts = req.ArcanumSlots.TryGetValue(p.Slot, out var s) ? s.Parts : new List<BomPart>();
            foreach (var x in bom.ArcanumCommon.Concat(slotParts))
            {
                if (x.Gift.StartsWith("Arcanum unlock", StringComparison.Ordinal) && unlockDone) continue;
                parts.Add(x);
            }
            return parts;
        }

        /// <summary>How many the account has: a currency, an item id, or (kind "name") every item with that name.</summary>
        public static long HaveOf(AccountData acc, string kind, int id, string name, IDictionary<int, ItemInfo> names)
        {
            if (kind == "wallet") return acc.Wallet.Get(id);
            if (kind == "item") return acc.Items.Get(id);
            if (kind == "name" && names != null)
                return acc.Items.Where(kv => names.TryGetValue(kv.Key, out var i) && Text.Lower(i.Name) == Text.Lower(name)).Sum(kv => kv.Value);
            return 0;
        }

        /// <summary>Counts of everything a "gain since reset" task watches.</summary>
        public static Dictionary<string, long> Snapshot(AccountData acc, Req req)
        {
            var s = new Dictionary<string, long>();
            foreach (var t in req.Today)
            {
                var a = t.Auto;
                if (a?.Type == "gain") s[a.Kind + ":" + a.Id] = a.Kind == "wallet" ? acc.Wallet.Get(a.Id) : acc.Items.Get(a.Id);
            }
            return s;
        }

        /// <summary>Item ids whose names/weights a refresh needs: armory entries and material items (all account items when a material is matched by name).</summary>
        public static IEnumerable<int> ItemIdsToFetch(Req req, AccountData acc)
        {
            var ids = req.Materials.Where(m => m.Kind == "item" && m.Id != 0).Select(m => m.Id);
            if (req.Materials.Any(m => m.Kind == "name")) ids = ids.Concat(acc.Items.Keys);
            return acc.ArmoryIds.Concat(ids).Distinct();
        }

        /// <summary>Item ids that need trading post prices.</summary>
        public static IEnumerable<int> PriceIds(Req req) => req.Materials.Where(m => m.Kind == "item" && m.Id != 0).Select(m => m.Id).Distinct();
    }
}
