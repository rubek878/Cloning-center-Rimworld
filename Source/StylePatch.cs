using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace KaminoCloning
{
    // Swaps the textures of the facility, accelerator and DNA sample for the style chosen in the mod settings.
    // The def keeps its normal texPath (Things/Building/KaminoFacility ...); right before the game builds the
    // graphic, the path is redirected to Things/Styles/<style>/<same name>. A restart applies a new choice.
    public static class StylePatch
    {
        private static readonly string[] Names = { "KaminoFacility", "KaminoAccelerator", "KaminoSample" };

        public static void Apply(Harmony harmony)
        {
            try
            {
                MethodInfo init = AccessTools.Method(typeof(GraphicData), "Init");
                if (init == null)
                {
                    Log.Warning("[CloningCenter] GraphicData.Init not found: the style setting has no effect, default textures are used.");
                    return;
                }
                harmony.Patch(init, prefix: new HarmonyMethod(typeof(StylePatch).GetMethod(nameof(Prefix), BindingFlags.Static | BindingFlags.NonPublic)));
            }
            catch (Exception ex)
            {
                Log.Warning("[CloningCenter] Style patch failed: " + ex.Message);
            }
        }

        private static void Prefix(GraphicData __instance)
        {
            try
            {
                string path = __instance.texPath;
                if (string.IsNullOrEmpty(path) || path.StartsWith("Things/Styles/"))
                {
                    return;
                }
                foreach (string name in Names)
                {
                    if (path == "Things/Building/" + name || path == "Things/" + name)
                    {
                        __instance.texPath = "Things/Styles/" + KaminoMod.StyleFolder + "/" + name;
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[CloningCenter] Style check failed: " + ex.Message);
            }
        }
    }
}
