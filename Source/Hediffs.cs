using System;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace KaminoCloning
{
    // Marks a clone made by the Kamino facility and remembers its clone type.
    // Gives the clone type's gear once the clone is fully grown.
    public class Hediff_KaminoClone : HediffWithComps
    {
        public CloneVariantDef variant;
        private bool kitGiven;
        private int nextCheckTick;

        public override string LabelInBrackets
        {
            get
            {
                string text = base.LabelInBrackets;
                if (variant == null)
                {
                    return text;
                }
                return text.NullOrEmpty() ? variant.label : variant.label + ", " + text;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref variant, "variant");
            Scribe_Values.Look(ref kitGiven, "kitGiven", false);
        }

        public override void PostTick()
        {
            base.PostTick();
            CheckGrownUp();
        }

        public override void PostTickInterval(int delta)
        {
            base.PostTickInterval(delta);
            CheckGrownUp();
        }

        private void CheckGrownUp()
        {
            if (kitGiven)
            {
                return;
            }
            int now = Find.TickManager.TicksGame;
            if (now < nextCheckTick)
            {
                return;
            }
            nextCheckTick = now + 250;

            Pawn p = pawn;
            if (p == null || p.Dead || !p.Spawned || p.apparel == null || p.equipment == null)
            {
                return;
            }
            if (p.DevelopmentalStage != DevelopmentalStage.Adult)
            {
                return;
            }

            kitGiven = true;
            try
            {
                KaminoCloneUtility.GiveKit(p, variant);
            }
            catch (Exception ex)
            {
                Log.Error("[CloningCenter] Could not give clone kit: " + ex);
            }
        }
    }

    // Command aura: every pulse, allies within the radius get a short-lived buff hediff.
    public class HediffCompProperties_CommandAura : HediffCompProperties
    {
        public float radius = 9.9f;
        public HediffDef buffHediff;
        public int intervalTicks = 60;

        public HediffCompProperties_CommandAura()
        {
            compClass = typeof(HediffComp_CommandAura);
        }
    }

    public class HediffComp_CommandAura : HediffComp
    {
        private int nextPulseTick;

        private HediffCompProperties_CommandAura Props
        {
            get { return (HediffCompProperties_CommandAura)props; }
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            Pulse();
        }

        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            Pulse();
        }

        private void Pulse()
        {
            int now = Find.TickManager.TicksGame;
            if (now < nextPulseTick)
            {
                return;
            }
            nextPulseTick = now + Math.Max(10, Props.intervalTicks);

            Pawn source = Pawn;
            if (source == null || !source.Spawned || source.Dead || source.Downed || Props.buffHediff == null)
            {
                return;
            }

            foreach (Pawn other in GenRadial.RadialDistinctThingsAround(source.Position, source.Map, Props.radius, true).OfType<Pawn>())
            {
                if (other == source || other.Dead || other.health == null || other.Faction != source.Faction)
                {
                    continue;
                }
                if (other.RaceProps == null || !other.RaceProps.Humanlike)
                {
                    continue;
                }
                Hediff buff = other.health.hediffSet.GetFirstHediffOfDef(Props.buffHediff);
                if (buff == null)
                {
                    buff = HediffMaker.MakeHediff(Props.buffHediff, other);
                    other.health.AddHediff(buff);
                }
                // The buff fades on its own (severityPerDay in XML), so refresh it while the aura is in range.
                buff.Severity = 1f;
            }
        }
    }

    public static class KaminoCloneUtility
    {
        // Applied right after a clone is born in a facility vat: marker hediff, skills, traits, extra hediffs.
        // Removes every trait the donor passed on (traits that come from genes stay, they are part of the genes).
        public static void StripTraits(Pawn pawn)
        {
            if (pawn.story == null || pawn.story.traits == null)
            {
                return;
            }
            foreach (Trait trait in pawn.story.traits.allTraits.ToList())
            {
                if (trait.sourceGene == null)
                {
                    pawn.story.traits.RemoveTrait(trait, false);
                }
            }
            pawn.story.traits.RecalculateSuppression();
            if (pawn.skills != null)
            {
                pawn.skills.DirtyAptitudes();
            }
            pawn.Notify_DisabledWorkTypesChanged();
        }

        public static void ApplyAtBirth(Pawn pawn, CloneVariantDef variant, bool noTraits)
        {
            Hediff_KaminoClone marker = HediffMaker.MakeHediff(KaminoDefOf.KaminoClone, pawn) as Hediff_KaminoClone;
            if (marker != null)
            {
                marker.variant = variant;
                pawn.health.AddHediff(marker);
            }

            if (noTraits)
            {
                StripTraits(pawn);
            }

            if (variant == null)
            {
                return;
            }

            if (variant.skills != null && pawn.skills != null)
            {
                foreach (SkillEntry entry in variant.skills)
                {
                    if (entry == null || entry.skill == null)
                    {
                        continue;
                    }
                    SkillRecord record = pawn.skills.GetSkill(entry.skill);
                    if (record == null)
                    {
                        continue;
                    }
                    record.Level = entry.level;
                    if (entry.passion != Passion.None)
                    {
                        record.passion = entry.passion;
                    }
                }
            }

            if (variant.traits != null && pawn.story != null && pawn.story.traits != null)
            {
                foreach (TraitEntry entry in variant.traits)
                {
                    if (entry == null || entry.trait == null || pawn.story.traits.HasTrait(entry.trait))
                    {
                        continue;
                    }
                    try
                    {
                        pawn.story.traits.GainTrait(new Trait(entry.trait, entry.degree, false), false);
                    }
                    catch (Exception ex)
                    {
                        Log.Warning("[CloningCenter] Could not add trait " + entry.trait.defName + ": " + ex.Message);
                    }
                }
            }

            if (variant.hediffs != null)
            {
                foreach (HediffDef def in variant.hediffs)
                {
                    if (def == null || pawn.health.hediffSet.HasHediff(def))
                    {
                        continue;
                    }
                    pawn.health.AddHediff(HediffMaker.MakeHediff(def, pawn));
                }
            }

            if (variant.growthHediff != null && !pawn.health.hediffSet.HasHediff(variant.growthHediff))
            {
                pawn.health.AddHediff(HediffMaker.MakeHediff(variant.growthHediff, pawn));
            }
        }

        // Gear is given once the clone is an adult (a newborn cannot wear a flak vest).
        public static void GiveKit(Pawn pawn, CloneVariantDef variant)
        {
            if (variant == null)
            {
                return;
            }

            if (variant.growthHediff != null)
            {
                Hediff slow = pawn.health.hediffSet.GetFirstHediffOfDef(variant.growthHediff);
                if (slow != null)
                {
                    pawn.health.RemoveHediff(slow);
                }
            }

            if (KaminoMod.GiveRank)
            {
                TryGiveRank(pawn, variant.startingRank);
            }

            if (!KaminoMod.GiveGear)
            {
                return;
            }

            if (variant.apparel != null)
            {
                foreach (ThingDef def in variant.apparel)
                {
                    if (def == null)
                    {
                        continue;
                    }
                    ThingDef stuff = def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null;
                    Apparel apparel = ThingMaker.MakeThing(def, stuff) as Apparel;
                    if (apparel == null)
                    {
                        continue;
                    }
                    if (!ApparelUtility.HasPartsToWear(pawn, def))
                    {
                        apparel.Destroy();
                        continue;
                    }
                    pawn.apparel.Wear(apparel);
                    TryForceApparel(pawn, apparel);
                }
            }

            if (variant.weapon != null)
            {
                ThingDef stuff = variant.weapon.MadeFromStuff ? GenStuff.DefaultStuffFor(variant.weapon) : null;
                ThingWithComps weapon = ThingMaker.MakeThing(variant.weapon, stuff) as ThingWithComps;
                if (weapon != null)
                {
                    pawn.equipment.AddEquipment(weapon);
                }
            }
        }

        // Gives the clone a Rocket's Ranks rank. Done through reflection, so Rocket's Ranks stays optional:
        // without it (or with an unknown rank defName) nothing happens.
        private static void TryGiveRank(Pawn pawn, string rankDefName)
        {
            if (rankDefName.NullOrEmpty())
            {
                return;
            }
            try
            {
                Type rankDefType = AccessTools.TypeByName("RocketsRanks.RankDef");
                Type compType = AccessTools.TypeByName("RocketsRanks.CompRank");
                if (rankDefType == null || compType == null)
                {
                    return;   // Rocket's Ranks is not loaded
                }

                Def rank = GenDefDatabase.GetDef(rankDefType, rankDefName, false);
                if (rank == null)
                {
                    Log.Warning("[CloningCenter] Rocket's Ranks has no rank called " + rankDefName + " (startingRank in CloneVariants.xml).");
                    return;
                }

                ThingComp comp = null;
                foreach (ThingComp c in pawn.AllComps)
                {
                    if (c != null && compType.IsInstanceOfType(c))
                    {
                        comp = c;
                        break;
                    }
                }
                if (comp == null)
                {
                    return;
                }

                System.Reflection.MethodInfo setRank = AccessTools.Method(compType, "SetRank");
                if (setRank == null)
                {
                    return;
                }
                // SetRank(RankDef newRank, string citation = null, Pawn presentedBy = null, int ceremonyQuality = -1)
                setRank.Invoke(comp, new object[] { rank, null, null, -1 });
            }
            catch (Exception ex)
            {
                Log.Warning("[CloningCenter] Could not give starting rank: " + ex.Message);
            }
        }

        // Marks the apparel as "forced" so the clone's apparel policy does not strip it right away.
        // Done through reflection so a rename in a future game version cannot break the build.
        private static void TryForceApparel(Pawn pawn, Apparel apparel)
        {
            try
            {
                object outfits = AccessTools.Field(typeof(Pawn), "outfits") != null ? AccessTools.Field(typeof(Pawn), "outfits").GetValue(pawn) : null;
                if (outfits == null)
                {
                    return;
                }
                System.Reflection.FieldInfo handlerField = AccessTools.Field(outfits.GetType(), "forcedHandler");
                object handler = handlerField != null ? handlerField.GetValue(outfits) : null;
                if (handler == null)
                {
                    return;
                }
                System.Reflection.MethodInfo setForced = AccessTools.Method(handler.GetType(), "SetForced");
                if (setForced != null)
                {
                    setForced.Invoke(handler, new object[] { apparel, true });
                }
            }
            catch (Exception)
            {
                // Not critical.
            }
        }
    }
}
