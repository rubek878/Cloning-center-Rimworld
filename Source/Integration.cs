using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace KaminoCloning
{
    [StaticConstructorOnStartup]
    public static class Startup
    {
        static Startup()
        {
            Harmony harmony = new Harmony("rubek.cloning");
            harmony.PatchAll(typeof(Startup).Assembly);
            GrowthMomentPatch.Apply(harmony);
            StylePatch.Apply(harmony);
            foreach (MethodBase patched in harmony.GetPatchedMethods())
            {
                Log.Message("[CloningCenter] patched " + patched.DeclaringType + "." + patched.Name);
            }
        }
    }

    // What this mod knows about the embryo growing in a vat.
    public class VatClone : IExposable
    {
        public Pawn donor;
        public CloneVariantDef variant;   // null = standard clone
        public bool noTraits;
        public bool fromFacility;         // made by the Kamino facility (gets the clone type and grows up on its own)
        public HumanEmbryo embryo;

        public void ExposeData()
        {
            Scribe_References.Look(ref donor, "donor");
            Scribe_Defs.Look(ref variant, "variant");
            Scribe_Values.Look(ref noTraits, "noTraits", false);
            Scribe_Values.Look(ref fromFacility, "fromFacility", false);
            Scribe_References.Look(ref embryo, "embryo");
        }
    }

    // Remembers, for every vat, the clone that is growing in it.
    public class KaminoGameComponent : GameComponent
    {
        private Dictionary<int, VatClone> clones = new Dictionary<int, VatClone>();

        public KaminoGameComponent(Game game)
        {
        }

        public static KaminoGameComponent Instance
        {
            get { return Current.Game == null ? null : Current.Game.GetComponent<KaminoGameComponent>(); }
        }

        public void Set(Thing vat, VatClone info)
        {
            clones[vat.thingIDNumber] = info;
        }

        public bool TryGet(Thing vat, out VatClone info)
        {
            return clones.TryGetValue(vat.thingIDNumber, out info) && info != null;
        }

        public void Remove(Thing vat)
        {
            clones.Remove(vat.thingIDNumber);
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref clones, "clones", LookMode.Value, LookMode.Deep);
            if (clones == null)
            {
                clones = new Dictionary<int, VatClone>();
            }
        }
    }
}
