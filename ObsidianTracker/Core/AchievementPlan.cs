using System.Collections.Generic;
using System.Linq;

namespace ObsidianTracker.Core
{
    /// <summary>
    /// Which achievements a refresh needs, found from the category list:
    /// weekly rift hunting / convergence achievements, map gift and legendary armor collections, and the mastery list.
    /// </summary>
    public class AchievementPlan
    {
        /// <summary>Weekly achievement id -> category name, in ascending id order.</summary>
        public readonly SortedDictionary<int, string> WeeklyCategory = new SortedDictionary<int, string>();
        /// <summary>Convergence-area achievements that may be weeklies; decided once their definitions are known.</summary>
        public readonly SortedDictionary<int, string> ConvergenceCandidates = new SortedDictionary<int, string>();
        /// <summary>Map gift and collection achievements, in category order (may repeat).</summary>
        public readonly List<int> GiftIds = new List<int>();
        public readonly List<int> MasteryIds = new List<int>();

        public static AchievementPlan From(Req req, IEnumerable<AchCategory> categories)
        {
            var plan = new AchievementPlan();
            string[] convAreas = { "convergence", "outer nayos", "mount balrior", "nexus of eternity" };
            foreach (var c in categories)
            {
                var n = Text.Lower(c.Name);
                if (n.Contains("weekly") && (n.Contains("rift hunting") || n.Contains("convergence")))
                    foreach (var a in c.AchievementIds) plan.WeeklyCategory[a] = c.Name;
                if (convAreas.Any(n.Contains))
                    foreach (var a in c.AchievementIds) plan.ConvergenceCandidates[a] = c.Name;
                if (req.MapGiftCategories.Contains(c.Id) || n.Contains("legendary armor"))
                    plan.GiftIds.AddRange(c.AchievementIds);
            }
            plan.MasteryIds.AddRange(req.MasteryAchievements.Select(a => a.Id));
            return plan;
        }

        /// <summary>Achievement definitions to fetch (names, tiers, flags).</summary>
        public IEnumerable<int> DefinitionIds =>
            ConvergenceCandidates.Keys.Concat(WeeklyCategory.Keys).Concat(GiftIds).Concat(MasteryIds).Distinct();

        /// <summary>Marks convergence achievements named or flagged weekly (not challenges) as weekly.</summary>
        public void ResolveWeeklies(IDictionary<int, AchDef> defs)
        {
            foreach (var aid in ConvergenceCandidates.Keys)
            {
                if (WeeklyCategory.ContainsKey(aid)) continue;
                var d = defs.Get(aid) ?? new AchDef();
                var name = Text.Lower(d.Name);
                if ((name.Contains("weekly") || d.Flags.Contains("Weekly")) && !name.Contains("challenge"))
                    WeeklyCategory[aid] = "Weekly Convergence";
            }
        }

        /// <summary>Account progress to fetch, after <see cref="ResolveWeeklies"/>.</summary>
        public IEnumerable<int> ProgressIds => MasteryIds.Concat(WeeklyCategory.Keys).Concat(GiftIds).Distinct();
    }
}
