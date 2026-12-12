using System.Collections.Generic;
using RimWorld;
using Verse;

namespace KaminoCloning
{
    // One skill line of a clone type: <li><skill>Shooting</skill><level>10</level><passion>Major</passion></li>
    public class SkillEntry
    {
        public SkillDef skill;
        public int level = 0;
        public Passion passion = Passion.None;
    }

    // One trait line of a clone type: <li><trait>Tough</trait><degree>0</degree></li>
    public class TraitEntry
    {
        public TraitDef trait;
        public int degree = 0;
    }

    // A clone type. Plain XML def, edit or add your own in Defs/CloneVariants.xml.
    public class CloneVariantDef : Def
    {
        // Skill levels (and passions) set when the clone is born.
        public List<SkillEntry> skills;

        // Traits added when the clone is born (on top of the ones copied from the donor).
        public List<TraitEntry> traits;

        // Hediffs added when the clone is born (e.g. the ARC command aura).
        public List<HediffDef> hediffs;

        // Gear handed over when the clone has finished growing up.
        public List<ThingDef> apparel;
        public ThingDef weapon;

        // defName of a Rocket's Ranks rank (e.g. Rank_Corporal) given to the clone once it is grown up.
        // Needs the Rocket's Ranks mod; without it, or with an unknown defName, this is simply skipped.
        public string startingRank;

        // How many times longer this clone takes to make (embryo and growing up). 1 = normal speed.
        public float timeFactor = 1f;

        // Slows the growing child in the vat by 1/timeFactor (vanilla only speeds growth through its stat,
        // so this hediff carries the matching factor). Removed once the clone is an adult.
        public HediffDef growthHediff;
    }

    // One upgrade level of the facility. Paid from the colony's stockpiles when the player clicks "Upgrade".
    public class UpgradeTier
    {
        public string label = "upgrade";

        // Added to the facility's growth speed multiplier.
        public float speedBonus = 0.5f;

        // <li><thingDef>Steel</thingDef><count>300</count></li>
        public List<ThingDefCountClass> cost;
    }

    // Settings of the facility building, set in XML with <modExtensions>.
    public class KaminoFacilityExtension : DefModExtension
    {
        // Upgrade levels, in order. Each one is bought once; bonuses stack.
        public List<UpgradeTier> upgrades;

        // Item that boosts the whole facility for a while (go-juice). Leave out to disable the boost.
        public ThingDef boostItem;

        // The growth speed multiplier is multiplied by this while the boost lasts.
        public float boostMultiplier = 2f;

        // How long one dose lasts, in ticks (60000 = one day).
        public int boostDurationTicks = 30000;

        // Nutrition tank: the facility stores food and tops up the vats next to it.
        public float nutritionCapacity = 150f;
        public List<ThingDef> nutritionFoods;          // default food selection (the player can change it in the game)
        public float vatNutritionCapacity = 50f;      // how much nutrition a vat next to the facility can hold (vanilla: 10)

        // Growth speed multiplier the facility gives to every working vat next to it.
        public float baseSpeed = 1.5f;

        // Extra speed for every active Kamino growth accelerator linked to the facility.
        public float perModule = 0.5f;

        // How many cells away from the 5x5 footprint a growth vat may be and still count as "next to" the facility.
        public int adjacency = 1;

        // How much of the extra speed is paid for in extra power (0 = free, 1 = power scales with speed).
        public float extraPowerPerSpeed = 0.6f;
    }

    // Used by the "command presence" mood thought: buff hediffs in the order of the thought's stages.
    // The highest stage whose buff the pawn currently has is shown (e.g. ARC buff beats officer buff).
    public class KaminoThoughtExtension : DefModExtension
    {
        public List<HediffDef> buffHediffs;
    }

    [DefOf]
    public static class KaminoDefOf
    {
        public static HediffDef KaminoClone;
        public static JobDef KaminoInsertTemplate;
        public static ThingDef KaminoDNASample;
        public static JobDef KaminoFillWithSample;

        static KaminoDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(KaminoDefOf));
        }
    }
}
