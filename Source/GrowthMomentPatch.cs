using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace KaminoCloning
{
    // Children get "growth moment" letters (at about 3, 7, 10 and 13) where the player picks a new trait or passion.
    // Clones made by this mod skip them. The letters are intercepted when they are about to be shown, so no game
    // internals have to be touched; if the letter class is not found the patch simply does nothing.
    public static class GrowthMomentPatch
    {
        public static void Apply(Harmony harmony)
        {
            try
            {
                MethodInfo prefix = typeof(GrowthMomentPatch).GetMethod(nameof(Prefix), BindingFlags.Static | BindingFlags.NonPublic);
                int count = 0;
                foreach (MethodInfo method in typeof(LetterStack).GetMethods(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (method.Name != "ReceiveLetter")
                    {
                        continue;
                    }
                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length == 0 || parameters[0].ParameterType != typeof(Letter))
                    {
                        continue;
                    }
                    harmony.Patch(method, prefix: new HarmonyMethod(prefix));
                    count++;
                }
                if (count == 0)
                {
                    Log.Warning("[CloningCenter] Could not find LetterStack.ReceiveLetter: clones will still get growth-moment choices.");
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[CloningCenter] Growth-moment patch failed: " + ex.Message);
            }
        }

        // Returns false (skip the letter) for a growth-moment letter that belongs to one of our clones.
        private static bool Prefix(Letter let)
        {
            try
            {
                if (let == null || !KaminoMod.SkipGrowthChoices || !let.GetType().Name.Contains("GrowthMoment"))
                {
                    return true;
                }
                foreach (FieldInfo field in let.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (field.FieldType == typeof(Pawn))
                    {
                        Pawn pawn = field.GetValue(let) as Pawn;
                        if (pawn != null && pawn.health != null && pawn.health.hediffSet.HasHediff(KaminoDefOf.KaminoClone))
                        {
                            return false;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[CloningCenter] Growth-moment check failed: " + ex.Message);
            }
            return true;
        }
    }
}
