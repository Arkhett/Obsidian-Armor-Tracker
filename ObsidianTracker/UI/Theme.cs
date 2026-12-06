using Blish_HUD;
using Blish_HUD.Content;
using Microsoft.Xna.Framework;
using MonoGame.Extended.BitmapFonts;
using ObsidianTracker.Core;

namespace ObsidianTracker.UI
{
    /// <summary>
    /// One palette, font set and texture set for every tab, in the game's own style: warm gold headings,
    /// cream titles, soft white text on dark translucent panels, rarity colours for items.
    /// </summary>
    internal static class Theme
    {
        // Obsidian look: volcanic black glass with a violet glow, pale lavender text.

        // Text
        public static readonly Color Accent = new Color(196, 160, 255);   // headings
        public static readonly Color TitleC = new Color(236, 228, 255);   // big titles
        public static readonly Color Text = new Color(226, 222, 236);
        public static readonly Color Muted = new Color(150, 142, 168);
        public static readonly Color Head = new Color(165, 150, 200);     // column titles

        // Status
        public static readonly Color Good = new Color(120, 220, 120);
        public static readonly Color Warn = new Color(255, 200, 80);
        public static readonly Color Bad = new Color(255, 110, 90);
        public static readonly Color Info = new Color(110, 180, 255);

        // Coins
        public static readonly Color GoldC = new Color(238, 197, 82);
        public static readonly Color SilverC = new Color(200, 200, 205);
        public static readonly Color CopperC = new Color(205, 127, 70);

        // Surfaces (drawn over the window texture)
        public static readonly Color Shade = new Color(10, 6, 18) * 0.62f;   // over the whole window texture
        public static readonly Color Card = new Color(22, 12, 36) * 0.70f;
        public static readonly Color RowAlt = new Color(18, 10, 30) * 0.55f;
        public static readonly Color Hover = new Color(168, 110, 255) * 0.12f;
        public static readonly Color Edge = new Color(168, 110, 255) * 0.28f;  // glassy top edge of cards
        public static readonly Color Track = new Color(6, 3, 12) * 0.80f;
        public static readonly Color Line = new Color(168, 110, 255) * 0.25f;

        public const int RowGap = 4;

        // Textures from the game files (ids used by other published modules).
        public static AsyncTexture2D GoldIcon => AsyncTexture2D.FromAssetId(156904);
        public static AsyncTexture2D SilverIcon => AsyncTexture2D.FromAssetId(156907);
        public static AsyncTexture2D CopperIcon => AsyncTexture2D.FromAssetId(156902);
        public static AsyncTexture2D CheckIcon => AsyncTexture2D.FromAssetId(154979);
        public static AsyncTexture2D CrossIcon => AsyncTexture2D.FromAssetId(154982);

        // Fonts
        public static BitmapFont Font(ContentService.FontSize size, bool bold = false) =>
            GameService.Content.GetFont(ContentService.FontFace.Menomonia, size, bold ? ContentService.FontStyle.Bold : ContentService.FontStyle.Regular);
        public static BitmapFont TitleFont => Font(ContentService.FontSize.Size24);
        public static BitmapFont SectionFont => Font(ContentService.FontSize.Size18);
        public static BitmapFont BodyFont => GameService.Content.DefaultFont16;
        public static BitmapFont SmallFont => GameService.Content.DefaultFont14;
        public static BitmapFont TinyFont => GameService.Content.DefaultFont12;

        public static Color Rarity(string rarity)
        {
            switch (rarity)
            {
                case "Junk": return new Color(170, 170, 170);
                case "Basic": return new Color(225, 225, 225);
                case "Fine": return new Color(74, 146, 236);
                case "Masterwork": return new Color(43, 184, 14);
                case "Rare": return new Color(237, 214, 30);
                case "Exotic": return new Color(235, 154, 1);
                case "Ascended": return new Color(234, 58, 132);
                case "Legendary": return new Color(159, 47, 244);
                default: return Text;
            }
        }

        /// <summary>Colour of a material group: Buy gold, Farm green, time-gated teal, Craft orange.</summary>
        public static Color Group(string group)
        {
            switch (group)
            {
                case "Buy": return GoldC;
                case "Farm": return new Color(120, 200, 110);
                case "Farm (time-gated)": return new Color(80, 205, 210);   // teal: violet is the theme itself
                case "Craft": return new Color(240, 150, 70);
                default: return Info;
            }
        }

        public static Color Of(Urgency u)
        {
            switch (u)
            {
                case Urgency.Done:
                case Urgency.Green: return Good;
                case Urgency.Yellow: return Warn;
                case Urgency.Red: return Bad;
                default: return Text;
            }
        }

        public static Color Of(Timing t)
        {
            switch (t)
            {
                case Timing.Now: return Good;
                case Timing.Soon: return Warn;
                case Timing.Later: return Text;
                default: return Muted;
            }
        }
    }
}
