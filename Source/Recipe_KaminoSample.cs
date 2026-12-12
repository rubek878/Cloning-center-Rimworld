using System.Collections.Generic;
using RimWorld;
using Verse;

namespace KaminoCloning
{
    // Surgery that takes a DNA sample from the patient. The sample is a reusable item linked to its donor.
    public class Recipe_KaminoSample : Recipe_Surgery
    {
        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            KaminoSample sample = ThingMaker.MakeThing(KaminoDefOf.KaminoDNASample) as KaminoSample;
            if (sample == null)
            {
                return;
            }
            sample.GetComp<CompHasPawnSources>().AddSource(pawn);
            if (pawn.Map != null)
            {
                GenSpawn.Spawn(sample, pawn.Position, pawn.Map, WipeMode.Vanish);
            }
        }
    }
}
