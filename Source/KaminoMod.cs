using UnityEngine;
using Verse;

namespace KaminoCloning
{
    public class KaminoSettings : ModSettings
    {
        public bool inheritTraits = true;
        public bool giveGear = false;
        public bool skipGrowthChoices = true;
        public bool giveRank = true;
        public int visualStyle;   // 0 Kamino, 1 Republic, 2 Biotech, 3 Dark

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inheritTraits, "inheritTraits", true);
            Scribe_Values.Look(ref giveGear, "giveGear", false);
            Scribe_Values.Look(ref skipGrowthChoices, "skipGrowthChoices", true);
            Scribe_Values.Look(ref giveRank, "giveRank", true);
            Scribe_Values.Look(ref visualStyle, "visualStyle", 0);
        }
    }

    // Shows up in Options > Mod settings.
    public class KaminoMod : Mod
    {
        public static KaminoSettings Settings;

        public KaminoMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<KaminoSettings>();
        }

        // Whether clones copy the donor's traits (the "no traits" order option can still turn it off per order).
        public static bool InheritTraits
        {
            get { return Settings == null || Settings.inheritTraits; }
        }

        // Whether grown-up clones are handed their clone type's armour and weapon automatically (off by default).
        public static bool GiveGear
        {
            get { return Settings != null && Settings.giveGear; }
        }

        // Whether clones skip the extra trait / passion choices children get while growing up (on by default).
        public static bool SkipGrowthChoices
        {
            get { return Settings == null || Settings.skipGrowthChoices; }
        }

        // Whether grown-up clones get the Rocket's Ranks rank of their clone type (needs Rocket's Ranks).
        public static bool GiveRank
        {
            get { return Settings == null || Settings.giveRank; }
        }

        public static readonly string[] StyleFolders = { "Kamino", "Republic", "Biotech", "Dark" };
        public static readonly string[] StyleLabels =
        {
            "Clean white (white hull, cyan glow)",
            "Republic military (olive metal, hazard stripes)",
            "Organic biotech (green tanks)",
            "Dark high-tech (black panels, neon)"
        };

        // Folder of the chosen texture set under Textures/Things/Styles/.
        public static string StyleFolder
        {
            get
            {
                int i = Settings == null ? 0 : Settings.visualStyle;
                return StyleFolders[Mathf.Clamp(i, 0, StyleFolders.Length - 1)];
            }
        }

        public override string SettingsCategory()
        {
            return "Cloning Center";
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard list = new Listing_Standard();
            list.Begin(inRect);
            list.CheckboxLabeled("Clones inherit the donor's traits", ref Settings.inheritTraits,
                "When off, no clone gets any trait from its donor (the clone type's own traits are still added). Genes and appearance are always copied.");
            list.Gap(6f);
            list.CheckboxLabeled("Give clones their armour and weapon automatically", ref Settings.giveGear,
                "When on, a clone gets the apparel and weapon of its clone type as soon as it is grown up. Off by default: you equip clones yourself.");
            list.Gap(6f);
            list.CheckboxLabeled("Clones skip growth-moment choices (no extra trait/passion to pick)", ref Settings.skipGrowthChoices,
                "When on, clones growing up in a vat never trigger the growth-moment letters where you choose a new trait or passion.");
            list.Gap(6f);
            list.CheckboxLabeled("Give clones their starting rank (needs Rocket's Ranks)", ref Settings.giveRank,
                "When on, a clone gets the Rocket's Ranks rank of its clone type once it is grown up.");
            list.Gap(10f);
            list.Label("Look of the cloning center, accelerators and DNA samples (restart the game to apply):");
            for (int i = 0; i < StyleLabels.Length; i++)
            {
                if (list.RadioButton(StyleLabels[i], Settings.visualStyle == i))
                {
                    Settings.visualStyle = i;
                }
            }
            list.End();
        }
    }
}
