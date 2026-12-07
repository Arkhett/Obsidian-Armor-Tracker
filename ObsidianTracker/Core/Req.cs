using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace ObsidianTracker.Core
{
    /// <summary>Targets, recipes and task texts for one armor weight (Data/req.*.json).</summary>
    public class Req
    {
        public string Weight = "Light";
        /// <summary>Crafting discipline that makes this weight at rating 500 (light: Tailor).</summary>
        public string Discipline = "Tailor";
        public List<Material> Materials = new List<Material>();
        public List<MasteryAch> MasteryAchievements = new List<MasteryAch>();
        public List<Piece> Pieces = new List<Piece>();
        public List<OneTime> OneTime = new List<OneTime>();
        public List<TodayTask> Today = new List<TodayTask>();
        public PieceBom PieceBom = new PieceBom();
        public List<int> MapGiftCategories = new List<int>();
        public List<MapGift> MapGifts = new List<MapGift>();
        public Dictionary<string, ArcanumSlot> ArcanumSlots = new Dictionary<string, ArcanumSlot>();
        public List<RequiredUnlock> RequiredUnlocks = new List<RequiredUnlock>();
        public List<Timegate> Timegates = new List<Timegate>();
        /// <summary>Word in the legendary item name that identifies each slot (light: crown, mantle, ...).</summary>
        public Dictionary<string, string> SlotWords = new Dictionary<string, string>();

        public static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            ContractResolver = new DefaultContractResolver { NamingStrategy = new SnakeCaseNamingStrategy() },
            MissingMemberHandling = MissingMemberHandling.Ignore,
            // The data uses null for "none" (e.g. a material without an item id); keep the field defaults.
            NullValueHandling = NullValueHandling.Ignore,
        };

        public static Req Parse(string json) => JsonConvert.DeserializeObject<Req>(json, JsonSettings);

        public static Req Load(Stream stream)
        {
            using (var reader = new StreamReader(stream)) return Parse(reader.ReadToEnd());
        }

        /// <summary>Deep copy, so per-refresh changes (material needs) never touch the loaded targets.</summary>
        public Req Clone() => Parse(JsonConvert.SerializeObject(this, JsonSettings));
    }

    public class Material
    {
        public string Key, Name, Kind, Group, UsedFor, How;
        public int Id;
        public long Need;
        public bool InfoOnly;
        public List<MaterialPlus> Plus;
    }

    public class MaterialPlus { public string Kind; public int Id; public long Mult; }
    public class MasteryAch { public int Id; public string Name, Type; }
    public class Piece
    {
        public int Order;
        public string Slot, Gift, Type;
        /// <summary>The legendary piece item id of this weight; 0 when unknown (then the armory is matched by slot word).</summary>
        public int ItemId;
    }
    public class OneTime { public string Task, Auto; }

    public class TodayTask
    {
        public string Id, Period, Task, Mat, Get, NeedAll, Where, How, Link, Takes, TimeNote, Wp, WpName, Wp2, Wp2Name, Wp3, Wp3Name;
        /// <summary>Short reward line for the Today tab; <see cref="Get"/> is the long form shown in the tooltip.</summary>
        public string Reward;
        public TaskAuto Auto;
        public List<ScheduleEntry> Schedule;
    }

    public class TaskAuto
    {
        public string Type, Kind, Mapchest, Pick, Which;
        public int Id;
        public long? Min;
        public List<string> Match;
    }

    public class ScheduleEntry { public string Name, Start; public int Every, Window; }

    public class PieceBom
    {
        public List<BomPart> Common = new List<BomPart>();
        public List<BomPart> Magic = new List<BomPart>();
        public List<BomPart> Might = new List<BomPart>();
        public List<BomPart> ArcanumCommon = new List<BomPart>();

        public List<BomPart> ForType(string type) => type == "might" ? Might : Magic;
    }

    public class BomPart { public string Gift, Key, Via; public long Qty; }

    public class MapGift
    {
        public string Key, Map, CurrencyItem, CurrencyWallet, Wp, WpName, Wp2, Wp2Name;
        public List<MapGiftMethod> Methods = new List<MapGiftMethod>();
    }

    public class MapGiftMethod
    {
        public string Name, Ach, AchName, PriceItem, Cost, Repeat, Rec, How, Link;
        public int? AchId, Lanterns, Price;
        public bool Vendor;
    }

    public class ArcanumSlot { public string Collection, Boss, Where; public List<BomPart> Parts = new List<BomPart>(); }
    public class RequiredUnlock { public string What, Check; }
    public class Timegate { public string Key, Gate, Extra, Competes; public double? PerDay; }
}
