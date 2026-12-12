using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace KaminoCloning
{
    // When an embryo that this mod put into a vat has finished growing, the mod makes the clone itself.
    [HarmonyPatch(typeof(Building_GrowthVat), "EmbryoBirth")]
    public static class Patch_EmbryoBirth
    {
        private static bool Prefix(Building_GrowthVat __instance, int ___startTick, float ___embryoStarvation)
        {
            KaminoGameComponent component = KaminoGameComponent.Instance;
            VatClone info;
            if (component == null || !component.TryGet(__instance, out info))
            {
                return true;
            }
            if (info.embryo == null || __instance.selectedEmbryo != info.embryo)
            {
                return true;
            }
            if (___startTick > Find.TickManager.TicksGame)
            {
                return false;
            }
            try
            {
                KaminoClones.Birth(__instance, info, ___embryoStarvation);
            }
            catch (Exception ex)
            {
                Log.Error("[CloningCenter] Clone birth failed: " + ex);
            }
            component.Remove(__instance);
            return false;
        }
    }

    // The vat shows "time until birth" as the raw tick count. With a facility and accelerators the embryo
    // really grows faster, so show the real remaining time instead of the vanilla 9 days.
    [HarmonyPatch(typeof(Building_GrowthVat), nameof(Building_GrowthVat.EmbryoGestationTicksRemaining), MethodType.Getter)]
    public static class Patch_GestationDisplay
    {
        private static void Postfix(Building_GrowthVat __instance, ref int __result)
        {
            if (__result <= 1 || __instance.Map == null)
            {
                return;
            }
            foreach (Building_KaminoFacility facility in __instance.Map.listerBuildings.AllBuildingsColonistOfClass<Building_KaminoFacility>())
            {
                if (facility.ServesVat(__instance))
                {
                    float speed = facility.EmbryoSpeed(__instance);
                    if (Math.Abs(speed - 1f) > 0.01f)
                    {
                        // Never reach 0 here: the vat itself ends the gestation when the real start tick passes.
                        __result = Math.Max(1, (int)(__result / speed));
                    }
                    return;
                }
            }
        }
    }

    // A vat next to a Kamino facility holds more nutrition than the vanilla 10 (the facility tops it up from its tank).
    [HarmonyPatch(typeof(Building_GrowthVat), nameof(Building_GrowthVat.NutritionNeeded), MethodType.Getter)]
    public static class Patch_VatNutritionCapacity
    {
        private static void Postfix(Building_GrowthVat __instance, ref float __result)
        {
            if (__instance.Map == null || (__instance.SelectedPawn == null && __instance.selectedEmbryo == null))
            {
                return;
            }
            foreach (Building_KaminoFacility facility in __instance.Map.listerBuildings.AllBuildingsColonistOfClass<Building_KaminoFacility>())
            {
                if (facility.ServesVat(__instance))
                {
                    __result = facility.VatCapacity - __instance.NutritionStored;
                    return;
                }
            }
        }
    }

    // Embryo removed or vat stopped: forget about it.
    [HarmonyPatch(typeof(Building_GrowthVat), "OnStop")]
    public static class Patch_VatStop
    {
        private static void Postfix(Building_GrowthVat __instance)
        {
            KaminoGameComponent component = KaminoGameComponent.Instance;
            if (component != null)
            {
                component.Remove(__instance);
            }
        }
    }

    // Right-click an empty growth vat: start a clone from a DNA sample.
    [HarmonyPatch(typeof(Building_GrowthVat), nameof(Building_GrowthVat.GetFloatMenuOptions))]
    public static class Patch_VatMenu
    {
        private static void Postfix(Building_GrowthVat __instance, Pawn selPawn, ref IEnumerable<FloatMenuOption> __result)
        {
            __result = Extend(__result, __instance, selPawn);
        }

        private static IEnumerable<FloatMenuOption> Extend(IEnumerable<FloatMenuOption> original, Building_GrowthVat vat, Pawn pawn)
        {
            foreach (FloatMenuOption option in original)
            {
                yield return option;
            }
            if (vat.Map == null || !KaminoClones.VatFree(vat))
            {
                yield break;
            }
            List<KaminoSample> samples = vat.Map.listerThings.ThingsOfDef(KaminoDefOf.KaminoDNASample)
                .OfType<KaminoSample>()
                .Where(s => KaminoClones.CanClone(s.Source) && !s.IsForbidden(pawn) && pawn.CanReserveAndReach(s, PathEndMode.ClosestTouch, Danger.Deadly))
                .ToList();
            if (samples.Count == 0 || !pawn.CanReserveAndReach(vat, PathEndMode.Touch, Danger.Deadly))
            {
                yield break;
            }
            yield return new FloatMenuOption("Clone from DNA sample...", () =>
            {
                List<FloatMenuOption> choices = new List<FloatMenuOption>();
                foreach (KaminoSample sample in samples)
                {
                    KaminoSample captured = sample;
                    choices.Add(new FloatMenuOption(Building_KaminoFacility.DonorName(captured), () =>
                    {
                        pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(KaminoDefOf.KaminoFillWithSample, vat, captured), JobTag.Misc);
                    }));
                }
                Find.WindowStack.Add(new FloatMenu(choices));
            });
        }
    }
}
