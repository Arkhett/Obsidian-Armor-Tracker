// The last account read of a set and weight, saved to disk and loaded at startup.
// Lets the window open with numbers while the API is read again.
using System;
using Newtonsoft.Json;

namespace LLLA.Core
{
    /// <summary>
    /// The last account read of one set and weight (account.&lt;weight&gt;.json next to the set's state.json), so the
    /// window opens with numbers at once while the API is read again. A model built from it is marked
    /// <see cref="TrackerModel.Saved"/>: the Today tab waits for live data.
    /// </summary>
    public class SavedAccount
    {
        /// <summary>Bump when the saved shape changes; older files are then ignored.</summary>
        public const int CurrentVersion = 1;

        /// <summary>Format version this file was saved with.</summary>
        public int Version = CurrentVersion;
        /// <summary>Id of the set and the armor weight this read belongs to.</summary>
        public string Set, Weight;
        /// <summary>When the API made the saved data (the "Updated ... ago" time).</summary>
        public DateTime DataUtc;
        /// <summary>The account data of the read.</summary>
        public AccountData Account;
        /// <summary>Item details, prices and achievement data of the read.</summary>
        public Catalog Catalog;
        /// <summary>The achievement plan the read was made with.</summary>
        public AchievementPlan Plan;

        /// <summary>The saved read as JSON text.</summary>
        public string ToJson() => JsonConvert.SerializeObject(this, Req.JsonSettings);

        /// <summary>The saved read, or null when the text is broken, of another version, set or weight, or incomplete.</summary>
        public static SavedAccount FromJson(string json, string set, string weight)
        {
            try
            {
                var s = JsonConvert.DeserializeObject<SavedAccount>(json, Req.JsonSettings);
                return s != null && s.Version == CurrentVersion && s.Set == set && s.Weight == weight
                    && s.Account != null && s.Catalog != null && s.Plan != null ? s : null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
