using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace ObsidianTracker.Core
{
    /// <summary>
    /// The Guides tab content (embedded Data/guides.json): topics in groups, each with sub-tabs of sections
    /// in our own words, waypoints, item icons, map images (ref/guides/) and links to the original guides.
    /// </summary>
    public class GuideBook
    {
        [JsonProperty("notice")] public string Notice;
        [JsonProperty("topics")] public List<GuideTopic> Topics = new List<GuideTopic>();

        public static GuideBook Load(Stream s)
        {
            using (var r = new StreamReader(s))
                return JsonConvert.DeserializeObject<GuideBook>(r.ReadToEnd());
        }

        /// <summary>
        /// The topic whose "guide" map covers material key <paramref name="key"/>, and the tab or section title to open
        /// ("" = the topic's start). Exact keys win over "prefix*" patterns; null when no guide covers it.
        /// </summary>
        public GuideTopic ForMaterial(string key, out string anchor)
        {
            anchor = null;
            if (string.IsNullOrEmpty(key)) return null;
            foreach (var exact in new[] { true, false })
                foreach (var t in Topics)
                    foreach (var g in t.Guide)
                        if (exact ? g.Key == key : GuideTopic.Matches(g.Key, key) && g.Key.EndsWith("*"))
                        {
                            anchor = g.Value ?? "";
                            return t;
                        }
            return null;
        }
    }

    public class GuideTopic
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("title")] public string Title;
        /// <summary>Header the topic is listed under on the left, e.g. "Time-gated".</summary>
        [JsonProperty("group")] public string Group;
        [JsonProperty("summary")] public string Summary;
        /// <summary>
        /// Materials this topic covers: req material key (or "prefix*") -> tab or section title to open, "" for the start.
        /// Drives the "Guide" button next to "Wiki" on the account tabs.
        /// </summary>
        [JsonProperty("guide")] public Dictionary<string, string> Guide = new Dictionary<string, string>();
        [JsonProperty("items")] public List<GuideItem> Items = new List<GuideItem>();
        /// <summary>Links to the original guides, shown as buttons under the title.</summary>
        [JsonProperty("links")] public List<GuideSource> Links = new List<GuideSource>();
        [JsonProperty("tabs")] public List<GuideTab> Tabs = new List<GuideTab>();

        /// <summary>A "guide" key matches a material key exactly, or by prefix when it ends in "*".</summary>
        public static bool Matches(string pattern, string key) =>
            pattern.EndsWith("*") ? key.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.Ordinal) : pattern == key;

        /// <summary>Tab index and section (null = whole tab) for an anchor: a tab title first, then a section title; (0, null) if none.</summary>
        public int FindAnchor(string anchor, out GuideSection section)
        {
            section = null;
            var tabs = Tabs;
            if (string.IsNullOrEmpty(anchor)) return 0;
            var ti = tabs.FindIndex(t => string.Equals(t.Title, anchor, StringComparison.OrdinalIgnoreCase));
            if (ti >= 0) return ti;
            for (var i = 0; i < tabs.Count; i++)
            {
                section = tabs[i].Sections.Find(x => string.Equals(x.Title, anchor, StringComparison.OrdinalIgnoreCase));
                if (section != null) return i;
            }
            return 0;
        }
    }

    public class GuideTab
    {
        [JsonProperty("title")] public string Title;
        [JsonProperty("sections")] public List<GuideSection> Sections = new List<GuideSection>();
    }

    public class GuideSection
    {
        [JsonProperty("title")] public string Title;
        [JsonProperty("text")] public string Text;
        [JsonProperty("steps")] public List<string> Steps = new List<string>();
        [JsonProperty("items")] public List<GuideItem> Items = new List<GuideItem>();
        [JsonProperty("wps")] public List<GuideWp> Wps = new List<GuideWp>();
        /// <summary>Path under ref/, e.g. "guides/skywatch.jpg"; the numbered markers are listed in <see cref="Wps"/>.</summary>
        [JsonProperty("image")] public string Image;
        [JsonProperty("image_note")] public string ImageNote;
        /// <summary>Starts folded; the title toggles it.</summary>
        [JsonProperty("collapsed")] public bool Collapsed;
        /// <summary>How the dev scripts drew <see cref="Image"/>; the module ignores it.</summary>
        [JsonProperty("map_image")] public GuideMapImage MapImage;
    }

    /// <summary>Recipe for a map image: official tiles of one map (or an overview of several) with our markers.</summary>
    public class GuideMapImage
    {
        [JsonProperty("file")] public string File;
        [JsonProperty("map")] public int Map;
        [JsonProperty("continent")] public int Continent = 1;
        [JsonProperty("floor")] public int? Floor;
        [JsonProperty("zoom")] public int? Zoom;
        /// <summary>"map" (whole map), "markers" (crop around the markers) or "rect" (see <see cref="Rect"/>).</summary>
        [JsonProperty("bounds")] public string Bounds;
        [JsonProperty("rect")] public List<int> Rect;
        /// <summary>Draw lines between the markers in number order.</summary>
        [JsonProperty("route")] public bool Route;
        /// <summary>Overview image: these maps are outlined and named on a wide view.</summary>
        [JsonProperty("overview")] public List<int> Overview;
    }

    /// <summary>An item or wallet currency shown as an icon; name, icon and chat link come from the public API.</summary>
    public class GuideItem
    {
        [JsonProperty("id")] public int Id;
        /// <summary>"item" (default) or "currency".</summary>
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("name")] public string Name;
        [JsonProperty("icon")] public string Icon;
        [JsonProperty("chat_link")] public string ChatLink;
        [JsonProperty("note")] public string Note;
    }

    /// <summary>A place: waypoint button, optional NPC, cost and limit, and its marker number on the section image.</summary>
    public class GuideWp
    {
        /// <summary>Marker number on the section image; 0 when the section has no image.</summary>
        [JsonProperty("n")] public int N;
        /// <summary>Waypoint name.</summary>
        [JsonProperty("name")] public string Name;
        [JsonProperty("code")] public string Code;
        [JsonProperty("note")] public string Note;
        [JsonProperty("npc")] public string Npc;
        [JsonProperty("cost")] public string Cost;
        [JsonProperty("limit")] public string Limit;
        /// <summary>Map id, when it differs from the section image's map.</summary>
        [JsonProperty("map")] public int? Map;
        /// <summary>Continent coordinates of the marker; without it the marker sits on the waypoint.</summary>
        [JsonProperty("coord")] public List<double> Coord;
    }

    public class GuideSource
    {
        [JsonProperty("title")] public string Title;
        [JsonProperty("site")] public string Site;
        [JsonProperty("author")] public string Author;
        [JsonProperty("url")] public string Url;
        [JsonProperty("updated")] public string Updated;
        [JsonProperty("read")] public string Read;
    }
}
