using RimWorld;
using Verse;

namespace KaminoCloning
{
    // Small mood bonus while a pawn is under an officer's or ARC trooper's command aura.
    // The aura gives a short-lived buff hediff to allies nearby (see HediffComp_CommandAura);
    // this thought is active exactly as long as one of the listed buff hediffs is on the pawn.
    public class ThoughtWorker_KaminoCommand : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            KaminoThoughtExtension ext = def.GetModExtension<KaminoThoughtExtension>();
            if (ext == null || ext.buffHediffs == null || p == null || p.health == null)
            {
                return ThoughtState.Inactive;
            }
            for (int i = ext.buffHediffs.Count - 1; i >= 0; i--)
            {
                HediffDef buff = ext.buffHediffs[i];
                if (buff != null && p.health.hediffSet.HasHediff(buff))
                {
                    return ThoughtState.ActiveAtStage(i);
                }
            }
            return ThoughtState.Inactive;
        }
    }
}
