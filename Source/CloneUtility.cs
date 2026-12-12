using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace KaminoCloning
{
    // Everything the mod needs to clone a pawn on its own (no other cloning mod required).
    public static class KaminoClones
    {
        private static readonly FieldInfo GeneSetField = AccessTools.Field(typeof(GeneSetHolderBase), "geneSet");

        public static bool CanClone(Pawn donor)
        {
            return donor != null
                && !donor.Destroyed
                && donor.RaceProps != null
                && donor.RaceProps.Humanlike
                && donor.story != null
                && donor.genes != null
                && donor.kindDef != null;
        }

        // A growth vat that is empty and ready for a new embryo.
        public static bool VatFree(Building_GrowthVat vat)
        {
            if (vat == null || vat.Destroyed || !vat.Spawned || vat.Working || !vat.PowerOn)
            {
                return false;
            }
            if (vat.SelectedPawn != null || vat.selectedEmbryo != null)
            {
                return false;
            }
            return !vat.innerContainer.Any(thing => thing is Pawn || thing is HumanEmbryo);
        }

        // Puts a new embryo of the donor into the vat. The vat then gestates it like any other embryo.
        public static bool TryStartEmbryo(Building_GrowthVat vat, Pawn donor, CloneVariantDef variant, bool noTraits, bool fromFacility)
        {
            if (!VatFree(vat) || !CanClone(donor))
            {
                return false;
            }
            HumanEmbryo embryo = ThingMaker.MakeThing(ThingDefOf.HumanEmbryo) as HumanEmbryo;
            if (embryo == null)
            {
                return false;
            }
            embryo.GetComp<CompHasPawnSources>().AddSource(donor);
            PopulateGenePreview(embryo, donor);
            if (!vat.innerContainer.TryAdd(embryo, true))
            {
                embryo.Destroy();
                return false;
            }
            vat.SelectEmbryo(embryo);

            KaminoGameComponent component = KaminoGameComponent.Instance;
            if (component != null)
            {
                component.Set(vat, new VatClone
                {
                    donor = donor,
                    variant = variant,
                    noTraits = noTraits,
                    fromFacility = fromFacility,
                    embryo = embryo
                });
            }
            return true;
        }

        // Shows the donor's genes on the embryo in the vat.
        private static void PopulateGenePreview(HumanEmbryo embryo, Pawn donor)
        {
            if (GeneSetField == null)
            {
                return;
            }
            GeneSet set = new GeneSet();
            foreach (Gene gene in donor.genes.GenesListForReading)
            {
                set.AddGene(gene.def);
            }
            set.SetNameDirect(donor.genes.xenotypeName);
            GeneSetField.SetValue(embryo, set);
        }

        public static PawnKindDef KindFor(Pawn donor)
        {
            if (!(donor.kindDef is CreepJoinerFormKindDef) && donor.kindDef.race == donor.def)
            {
                return donor.kindDef;
            }
            PawnKindDef found = DefDatabase<PawnKindDef>.AllDefsListForReading
                .FirstOrDefault(kind => kind.race == donor.def && !(kind is CreepJoinerFormKindDef));
            return found ?? PawnKindDefOf.Colonist;
        }

        // ---------- birth ----------

        // Born from the vat. Clones are always born healthy: no stillbirth, no infant illness.
        public static void Birth(Building_GrowthVat vat, VatClone info, float embryoStarvation)
        {
            Pawn donor = info.donor;
            if (!CanClone(donor))
            {
                Messages.Message("The donor of this clone is gone, the embryo is lost.", vat, MessageTypeDefOf.NegativeEvent, false);
                return;
            }

            if (vat.Spawned)
            {
                EffecterDefOf.Birth.Spawn(vat, vat.Map, 1f);
            }

            PawnKindDef kind = KindFor(donor);
            string lastName = PawnNamingUtility.GetLastName(donor);
            PawnGenerationRequest request = new PawnGenerationRequest(
                kind, vat.Faction, PawnGenerationContext.NonPlayer, null,
                true, false, true, false, false, 1f, false, true, false, true, false, false, false, false, false,
                0f, 0f, null, 1f, null, null, null, null,
                (float?)null, 0f, 0f, donor.gender, lastName, null, null, null,
                true, false, false, false, null, null, XenotypeDefOf.Baseliner, null, null, 0f,
                DevelopmentalStage.Newborn, null, null, null, false, false, false, -1, 0, true);
            request.DontGivePreArrivalPathway = true;
            Pawn baby = PawnGenerator.GeneratePawn(request);

            bool inheritTraits = KaminoMod.InheritTraits && !info.noTraits;
            CopyFromDonor(donor, baby, inheritTraits);
            TryAutoNumber(baby);
            if (info.fromFacility)
            {
                KaminoCloneUtility.ApplyAtBirth(baby, info.variant, false);
            }

            IntVec3 cell = vat.InteractionCell;
            if (vat.Spawned)
            {
                FilthMaker.TryMakeFilth(cell, vat.Map, ThingDefOf.Filth_AmnioticFluid, Rand.RangeInclusive(4, 7));
            }
            if (!PawnUtility.TrySpawnHatchedOrBornPawn(baby, vat, cell))
            {
                Find.WorldPawns.PassToWorld(baby, PawnDiscardDecideMode.Discard);
            }

            if (embryoStarvation > 0f)
            {
                Hediff starvation = HediffMaker.MakeHediff(HediffDefOf.BioStarvation, baby);
                starvation.Severity = Math.Min(HediffDefOf.BioStarvation.maxSeverity, HediffDefOf.BioStarvation.maxSeverity * embryoStarvation);
                baby.health.AddHediff(starvation);
            }

            Find.LetterStack.ReceiveLetter(
                "Clone born: " + baby.LabelShort,
                baby.LabelShort + " has been born in the growth vat from " + donor.LabelShort + "'s DNA, healthy and well.",
                LetterDefOf.PositiveEvent, baby);
        }

        // If the "Clone Auto Number" mod is installed, name the clone CT-0001 style like it does for other clones.
        private static void TryAutoNumber(Pawn baby)
        {
            try
            {
                Type numbering = AccessTools.TypeByName("CloneAutoNumber.CloneNumbering");
                if (numbering == null)
                {
                    return;
                }
                object instance = AccessTools.Property(numbering, "Instance").GetValue(null, null);
                MethodInfo assign = AccessTools.Method(numbering, "Assign");
                if (instance == null || assign == null)
                {
                    return;
                }
                string label = assign.Invoke(instance, new object[] { baby }) as string;
                if (!string.IsNullOrEmpty(label))
                {
                    baby.Name = new NameSingle(label);
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[CloningCenter] Could not apply Clone Auto Number name: " + ex.Message);
            }
        }

        // ---------- copying the donor ----------

        public static void CopyFromDonor(Pawn donor, Pawn clone, bool inheritTraits)
        {
            // Genes
            foreach (Gene gene in clone.genes.GenesListForReading.ToList())
            {
                clone.genes.RemoveGene(gene);
            }
            foreach (Trait trait in clone.story.traits.allTraits.ToList())
            {
                if (trait.sourceGene == null)
                {
                    clone.story.traits.RemoveTrait(trait, false);
                }
            }
            Dictionary<Gene, Gene> copies = new Dictionary<Gene, Gene>();
            foreach (Gene gene in donor.genes.Endogenes)
            {
                copies[gene] = clone.genes.AddGene(gene.def, false);
            }
            foreach (Gene gene in donor.genes.Xenogenes)
            {
                copies[gene] = clone.genes.AddGene(gene.def, true);
            }
            foreach (KeyValuePair<Gene, Gene> pair in copies)
            {
                Gene overrider;
                if (pair.Value != null && pair.Key.overriddenByGene != null && copies.TryGetValue(pair.Key.overriddenByGene, out overrider))
                {
                    pair.Value.OverrideBy(overrider);
                }
            }
            clone.genes.SetXenotypeDirect(donor.genes.Xenotype);
            clone.genes.xenotypeName = donor.genes.xenotypeName;
            clone.genes.iconDef = donor.genes.iconDef;
            clone.genes.hybrid = donor.genes.hybrid;
            RefreshGeneCaches(clone.genes);
            if (clone.needs != null)
            {
                clone.needs.AddOrRemoveNeedsAsAppropriate();
            }
            clone.health.hediffSet.DirtyCache();

            // Traits (the clone's own non-gene traits were cleared above)
            if (inheritTraits)
            {
                foreach (Trait trait in donor.story.traits.allTraits)
                {
                    if (trait.sourceGene == null)
                    {
                        clone.story.traits.GainTrait(new Trait(trait.def, trait.Degree, trait.ScenForced), false);
                    }
                }
            }
            clone.story.traits.RecalculateSuppression();
            if (clone.skills != null)
            {
                clone.skills.DirtyAptitudes();
            }
            clone.Notify_DisabledWorkTypesChanged();

            // Appearance
            clone.story.favoriteColor = donor.story.favoriteColor;
            clone.story.hairDef = donor.story.hairDef;
            clone.story.HairColor = donor.story.HairColor;
            clone.story.SkinColorBase = donor.story.SkinColorBase;
            clone.story.skinColorOverride = donor.story.skinColorOverride;
            clone.story.furDef = donor.story.furDef;
            clone.story.headType = donor.story.headType;
            CopyAlienAppearance(donor, clone);
            clone.Drawer.renderer.SetAllGraphicsDirty();
        }

        // Pawn_GeneTracker keeps several cached values that go stale when genes are swapped around.
        private static void RefreshGeneCaches(Pawn_GeneTracker tracker)
        {
            try
            {
                foreach (string name in new[] { "cachedGenesAffectAge", "cachedHasCustomXenotype", "cachedCustomXenotype", "cachedTattoosVisible", "cachedWaterCellCost" })
                {
                    FieldInfo field = AccessTools.Field(typeof(Pawn_GeneTracker), name);
                    if (field != null)
                    {
                        field.SetValue(tracker, null);
                    }
                }
                foreach (string name in new[] { "cachedDamageFactors", "cachedAddictionChanceFactors" })
                {
                    FieldInfo field = AccessTools.Field(typeof(Pawn_GeneTracker), name);
                    IDictionary dictionary = field == null ? null : field.GetValue(tracker) as IDictionary;
                    if (dictionary != null)
                    {
                        dictionary.Clear();
                    }
                }
                FieldInfo hasWater = AccessTools.Field(typeof(Pawn_GeneTracker), "hasCachedWaterCost");
                if (hasWater != null)
                {
                    hasWater.SetValue(tracker, false);
                }
                MethodInfo recache = AccessTools.Method(typeof(Pawn_GeneTracker), "RecacheNeeds");
                if (recache != null)
                {
                    recache.Invoke(tracker, null);
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[CloningCenter] Could not refresh gene caches: " + ex.Message);
            }
        }

        // Humanoid Alien Races keeps its own colours/variants on a pawn comp. Best effort: copy that comp's data.
        private static void CopyAlienAppearance(Pawn donor, Pawn clone)
        {
            try
            {
                ThingComp donorComp = donor.AllComps.FirstOrDefault(c => c.GetType().Name == "AlienComp");
                ThingComp cloneComp = clone.AllComps.FirstOrDefault(c => c.GetType().Name == "AlienComp");
                if (donorComp == null || cloneComp == null || donorComp.GetType() != cloneComp.GetType())
                {
                    return;
                }
                foreach (FieldInfo field in donorComp.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (field.IsInitOnly || field.DeclaringType == typeof(ThingComp) || typeof(Thing).IsAssignableFrom(field.FieldType))
                    {
                        continue;
                    }
                    object value = field.GetValue(donorComp);
                    if (value is IDictionary || value is IList)
                    {
                        value = Activator.CreateInstance(value.GetType(), value);
                    }
                    field.SetValue(cloneComp, value);
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[CloningCenter] Could not copy alien race appearance: " + ex.Message);
            }
        }
    }
}
