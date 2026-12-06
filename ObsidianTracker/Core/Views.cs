using System;
using System.Collections.Generic;
using System.Linq;

namespace ObsidianTracker.Core
{
    public enum Urgency { None, Done, Green, Yellow, Red }

    /// <summary>A time-gated or slow resource with the player's pace.</summary>
    public class TimegateRow
    {
        public Timegate Gate;
        public MaterialRow Mat;
        /// <summary>Net gain per day from the refresh history; null while there is too little history.</summary>
        public double? Rate;
        /// <summary>Days left at the player's pace / at the hard daily cap.</summary>
        public double? DaysYou, DaysMax;
        public double SortDays => DaysYou ?? DaysMax ?? 0;
        public Urgency Urgency;

        public string PaceText => Rate.HasValue ? Fmt1(Rate.Value) : (Mat.Left > 0 ? "collecting data" : "-");
        public string DaysYouText => Mat.Left <= 0 ? "done" : (DaysYou.HasValue ? Text.JsRound(DaysYou.Value).ToString() : (Rate.HasValue ? "no progress yet" : "-"));
        public string DaysMaxText => DaysMax.HasValue ? Text.JsRound(DaysMax.Value).ToString() : "-";

        private static string Fmt1(double x) => (Text.JsRound(x * 10) / 10).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public class TimegatePlan
    {
        /// <summary>Slowest open resources first, finished ones last.</summary>
        public List<TimegateRow> Rows = new List<TimegateRow>();
        public TimegateRow Bottleneck;
        public double? BottleneckDays;
        public string BottleneckText;
    }

    public class UnlockRow
    {
        public RequiredUnlock Def;
        /// <summary>True / false, or null when it cannot be read from the API.</summary>
        public bool? Done;
        public string Details;
        public string StatusLabel => Done == true ? "DONE" : (Done == false ? "TO DO" : "CHECK");
    }

    public class ArcanumRow { public Piece Piece; public ArcanumSlot Slot; public bool Done; public string Progress; }

    public class PiecePart
    {
        public string Key, Gift, Name, Via;
        public long Need, Have;
        public double Pct;
        public bool Tradable;
        public double? FullGold, LeftGold;
    }

    public class PieceRow
    {
        public Piece Piece;
        public bool Crafted;
        public List<PiecePart> Parts = new List<PiecePart>();
        public double Pct, FullGold, LeftGold;
        public int FarmLeft;
        public int PartsDone => Parts.Count(x => x.Pct >= 1);
        public string StatusLabel => Crafted ? "CRAFTED" : (Pct >= 1 ? "READY TO CRAFT" : "in progress");
    }

    public class MapGiftMethodRow { public MapGiftMethod Def; public string Status; }

    public class MapGiftRow
    {
        public MapGift Def;
        public MaterialRow Mat;
        public string Lanterns, Vendor, Spare, Next;
        public int Affordable;
        public List<MapGiftMethodRow> Methods = new List<MapGiftMethodRow>();
    }

    public class Overview
    {
        public int Crafted;
        public double MaterialsPct, GoldNeeded, WalletGold;
        public int? SotoUnspent;
        /// <summary>Best rating in the discipline that crafts the tracked weight (Req.Discipline).</summary>
        public int CraftLevel;
        public List<string> OneTimeOpen = new List<string>();
        public List<AchRow> QuickWins = new List<AchRow>();
    }

    /// <summary>Rows for the Timegate Plan, Pieces and Map Gifts tabs, plus an overall summary.</summary>
    public static class Views
    {
        // ------------------------------------------------------------ timegates ----
        public static TimegatePlan Timegates(TrackerModel M)
        {
            var nowMs = Time.ToUnixMs(M.NowUtc);
            double? Measured(string key)
            {
                var cur = M.ByKey[key].Have;
                foreach (var h in M.State.History)
                {
                    var age = (nowMs - h.T) / 86400000.0;
                    if (age > 14) continue;
                    if (age < 0.8 || !h.V.ContainsKey(key)) return null;
                    return (cur - h.V[key]) / age;
                }
                return null;
            }
            var rows = new List<TimegateRow>();
            foreach (var tg in M.Req.Timegates)
            {
                var m = M.ByKey.Get(tg.Key);
                if (m == null) continue;
                var rate = Measured(tg.Key);
                var x = new TimegateRow
                {
                    Gate = tg, Mat = m, Rate = rate,
                    DaysYou = rate > 0 && m.Left > 0 ? m.Left / rate : null,
                    DaysMax = tg.PerDay is double pd && pd != 0 && m.Left > 0 ? m.Left / pd : (double?)null,
                };
                var d = x.DaysYou ?? x.DaysMax;
                x.Urgency = m.Left <= 0 ? Urgency.Done : ((d > 60) || (rate.HasValue && rate <= 0) ? Urgency.Red : (d > 20 ? Urgency.Yellow : (d.HasValue ? Urgency.Green : Urgency.None)));
                rows.Add(x);
            }
            var plan = new TimegatePlan();
            foreach (var x in rows.Where(r => r.Mat.Left > 0))
                if (plan.Bottleneck == null || x.SortDays > plan.Bottleneck.SortDays) plan.Bottleneck = x;
            if (plan.Bottleneck != null && (plan.Bottleneck.DaysYou ?? plan.Bottleneck.DaysMax).HasValue)
            {
                var dd = (plan.Bottleneck.DaysYou ?? plan.Bottleneck.DaysMax).Value;
                plan.BottleneckDays = dd;
                plan.BottleneckText = "Bottleneck right now: " + plan.Bottleneck.Mat.Name + " - about " + Text.JsRound(dd) + " days left -> earliest finish around " +
                    Time.Local(M.NowUtc.AddMilliseconds(dd * 86400000), M.Tz, "dd MMM yyyy") + " (if everything else keeps pace).";
            }
            else
            {
                plan.Bottleneck = null;
                plan.BottleneckText = "Not enough history yet to estimate a finish date - refresh at least once a day; estimates start after ~1 day.";
            }
            plan.Rows = rows.OrderBy(r => r.Mat.Left <= 0 ? 1 : 0).ThenByDescending(r => r.SortDays).ToList();
            return plan;
        }

        // -------------------------------------------------------------- unlocks ----
        public static List<UnlockRow> Unlocks(TrackerModel M)
        {
            var achByName = new Dictionary<string, AchRow>();
            foreach (var a in M.Ach) achByName[Text.Lower(a.Name)] = a;
            (bool?, string) Chk(string kind)
            {
                if (kind == "story")
                {
                    var e = achByName.Get("the eleventh hour");
                    var done = e != null && e.Done;
                    return (done, "final story chapter " + (done ? "done" : "not done"));
                }
                if (kind.StartsWith("aw:", StringComparison.Ordinal))
                    return (M.AstralWardTrained >= int.Parse(kind.Substring(3)), "Astral Ward " + M.AstralWardTrained + "/6 trained");
                if (kind == "hoo:5") return (M.HeartOfObscureTrained >= 5, "Heart of the Obscure " + M.HeartOfObscureTrained + "/5 trained");
                if (kind == "craft") { var d = M.Req.Discipline; var t = M.Acc.Crafting.Get(d); return (t >= 500, d + " " + t); }
                if (kind == "illuminating")
                {
                    var parts = new[] { "skywatch archipelago", "amnytas", "inner nayos" }.Select(n =>
                    {
                        var x = M.GiftAch.Get("illuminating " + n);
                        return (n, ok: x != null && (x.Done || x.Repeated != 0));
                    }).ToList();
                    return (parts.All(p => p.ok), string.Join(", ", parts.Select(p => p.n + " " + (p.ok ? "done" : "no"))));
                }
                if (kind == "ingifts")
                {
                    var a1 = M.GiftAch.Get("#7800");
                    AchRow a2 = null;
                    foreach (var kv in M.GiftAch) if (kv.Key.Contains("realm of dreams") && kv.Key.Contains("mastery")) a2 = kv.Value;
                    return (a1 != null && a1.Done && a2 != null && a2.Done,
                        "IN Mastery II " + (a1 != null ? a1.Progress : "?") + ", Realm of Dreams Mastery " + (a2 != null ? a2.Progress : "?"));
                }
                return (null, "check in game");
            }
            return M.Req.RequiredUnlocks.Where(u => u.Check != "collections").Select(u =>
            {
                var (done, details) = Chk(u.Check);
                return new UnlockRow { Def = u, Done = done, Details = details };
            }).ToList();
        }

        public static List<ArcanumRow> Arcanum(TrackerModel M) => M.Req.Pieces.Select(p =>
        {
            var s = M.Req.ArcanumSlots[p.Slot];
            var a = M.GiftAch.Get(Text.Lower(s.Collection));
            return new ArcanumRow { Piece = p, Slot = s, Done = a != null && a.Done, Progress = a != null ? a.Progress : "not started" };
        }).ToList();

        // --------------------------------------------------------------- pieces ----
        /// <summary>Materials are assigned to pieces in craft order: the first piece takes from the pool first.</summary>
        public static List<PieceRow> Pieces(TrackerModel M)
        {
            var pool = M.Mats.ToDictionary(m => m.Key, m => m.Have);
            return M.Req.Pieces.Select(p =>
            {
                var o = new PieceRow { Piece = p, Crafted = M.Crafted.Contains(p.Slot) };
                foreach (var part in Tracker.PieceParts(M.Req, p, M.CollectionDone))
                {
                    var m = M.ByKey[part.Key];
                    var q = part.Qty;
                    long have;
                    if (o.Crafted) have = q;
                    else { have = Math.Min(q, Math.Max(0, pool.Get(part.Key))); pool[part.Key] = pool.Get(part.Key) - have; }
                    var price = m.Buy ?? 0;
                    o.Parts.Add(new PiecePart
                    {
                        Key = part.Key, Gift = part.Gift, Name = m.Name, Via = part.Via, Need = q, Have = have, Pct = q != 0 ? (double)have / q : 1, Tradable = m.Tradable,
                        FullGold = price != 0 ? Text.Gold(q * price) : (double?)null,
                        LeftGold = price != 0 ? (q > have ? Text.Gold((q - have) * price) : 0) : (double?)null
                    });
                }
                o.Pct = o.Parts.Count > 0 ? o.Parts.Sum(x => x.Pct) / o.Parts.Count : 1;
                o.FullGold = o.Parts.Sum(x => x.FullGold ?? 0);
                o.LeftGold = o.Parts.Sum(x => x.LeftGold ?? 0);
                o.FarmLeft = o.Parts.Count(x => x.Pct < 1 && !x.Tradable);
                return o;
            }).ToList();
        }

        // ------------------------------------------------------------ map gifts ----
        /// <summary>Map currency kept for the Gift of Persistence.</summary>
        private static readonly Dictionary<string, long> Persistence = new Dictionary<string, long> { ["static"] = 1500, ["stardust"] = 1500, ["gasp"] = 1500 };

        public static List<MapGiftRow> MapGifts(TrackerModel M)
        {
            var ga = M.GiftAch;
            var wayfinder = M.AstralWardTrained >= 6;
            AchRow ByMethod(MapGiftMethod x) => ga.Get("#" + (x.AchId.HasValue ? x.AchId.ToString() : "undefined")) ?? ga.Get(Text.Lower(x.AchName));
            var output = new List<MapGiftRow>();
            foreach (var q in M.Req.MapGifts)
            {
                var m = M.ByKey[q.Key];
                var lant = q.Methods.FirstOrDefault(x => !string.IsNullOrEmpty(x.Ach));
                var la = lant != null ? ga.Get(Text.Lower(lant.Ach)) : null;
                var illum = la != null && (la.Done || la.Repeated != 0);
                var ci = M.ByKey[q.CurrencyItem];
                var spareI = Math.Max(0, ci.Have - ci.Need);
                var wl = M.ByKey[q.CurrencyWallet];
                var spareW = Math.Max(0, wl.Have - Persistence.Get(q.CurrencyWallet));
                var vend = q.Methods.First(x => x.Vendor);
                var aff = (int)Math.Floor((spareI + Math.Floor(spareW / 250.0)) / (vend.Price ?? 1));
                var oneTimeDone = q.Methods.Where(x => x.AchId.HasValue || !string.IsNullOrEmpty(x.AchName)).All(x => { var a = ByMethod(x); return a != null && a.Done; });
                var row = new MapGiftRow { Def = q, Mat = m, Affordable = aff };
                row.Next = m.Left <= 0 ? "Done - all 6 collected" : (!oneTimeDone ? "Finish the one-time achievements (Inner Nayos Mastery II, Realm of Dreams Mastery)" :
                    (!illum ? "Do the lantern loop once (also unlocks the vendor)" :
                    (wayfinder && aff >= 1 ? "Buy " + Math.Min(aff, m.Left) + " from Gharr Leadclaw with spare currency, then lantern loops" : "Repeat the lantern loop")));
                var missing = new List<string>();
                if (!illum) missing.Add("Illuminating achievement");
                if (!wayfinder) missing.Add("Wayfinder Mastery (Astral Ward 6)");
                row.Lanterns = la != null
                    ? (la.Done ? la.Max : la.Current) + "/" + la.Max + " lanterns, completed " + (la.Repeated + (la.Done && la.Repeated == 0 ? 1 : 0)) + " time(s)"
                    : "not started yet (0 lit)";
                row.Vendor = missing.Count > 0 ? "No - needs " + string.Join(" + ", missing) : "Yes";
                row.Spare = spareI + " " + ci.Name + " + " + spareW + " " + wl.Name + " spare (~" + aff + " gift" + (aff == 1 ? "" : "s") + ")";

                foreach (var x in q.Methods)
                {
                    string st;
                    if (!string.IsNullOrEmpty(x.Ach))
                    {
                        var l = ga.Get(Text.Lower(x.Ach));
                        st = l != null ? l.Current + "/" + l.Max + " lanterns lit, completed " + l.Repeated + " time(s)" : "not started yet (needs the map 100% explored)";
                    }
                    else if (x.AchId.HasValue || !string.IsNullOrEmpty(x.AchName))
                    {
                        var a = ByMethod(x);
                        st = a != null ? (a.Done ? "DONE - gift received" : "in progress: " + a.Progress) : "check in game";
                    }
                    else if (x.Vendor)
                    {
                        var miss = new List<string>();
                        if (!illum) miss.Add("Illuminating not done");
                        if (!wayfinder) miss.Add("no Wayfinder Mastery");
                        st = miss.Count > 0 ? "Locked: " + string.Join(", ", miss) : "Unlocked";
                    }
                    else st = "check in game (per character)";
                    row.Methods.Add(new MapGiftMethodRow { Def = x, Status = st });
                }
                output.Add(row);
            }
            return output;
        }

        // ------------------------------------------------------------- overview ----
        public static Overview Overview(TrackerModel M)
        {
            var counted = M.Mats.Where(m => !m.Def.InfoOnly).ToList();
            MasteryTotal soto = null;
            foreach (var t in M.Acc.MasteryTotals) if (Text.Lower(t.Region).Contains("obscure") || t.Region == "Sky") soto = t;
            var craft = M.Acc.Crafting.Get(M.Req.Discipline);
            var o = new Overview
            {
                Crafted = M.Crafted.Count,
                MaterialsPct = counted.Sum(m => m.Pct) / Math.Max(1, counted.Count),
                GoldNeeded = M.Mats.Sum(m => m.GoldLeft),
                WalletGold = Text.Gold(M.Acc.Wallet.Get(1)),
                SotoUnspent = soto != null ? soto.Earned - soto.Spent : (int?)null,
                CraftLevel = craft,
                QuickWins = M.Ach.Where(a => !a.Done).Take(5).ToList()
            };
            foreach (var x in M.Req.OneTime)
            {
                if (x.Auto == "astral" && M.AstralWardTrained >= 5) continue;
                if (x.Auto == "craft" && craft >= 500) continue;
                o.OneTimeOpen.Add(x.Task);
            }
            return o;
        }
    }
}
