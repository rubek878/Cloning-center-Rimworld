using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace KaminoCloning
{
    // A colonist carries a DNA sample to an ordinary growth vat and starts a clone there.
    public class JobDriver_FillWithSample : JobDriver
    {
        private const int FillDuration = 300;

        private Building_GrowthVat Vat
        {
            get { return job.GetTarget(TargetIndex.A).Thing as Building_GrowthVat; }
        }

        private KaminoSample Sample
        {
            get { return job.GetTarget(TargetIndex.B).Thing as KaminoSample; }
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (Vat == null || Sample == null || !KaminoClones.VatFree(Vat) || !KaminoClones.CanClone(Sample.Source))
            {
                return false;
            }
            if (!pawn.Reserve(Vat, job, 1, -1, null, errorOnFailed))
            {
                return false;
            }
            return pawn.Reserve(Sample, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Vat == null || !KaminoClones.VatFree(Vat));
            job.count = 1;

            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(TargetIndex.B)
                .FailOnSomeonePhysicallyInteracting(TargetIndex.B);
            yield return Toils_Haul.StartCarryThing(TargetIndex.B, false, false, false, true, false);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Wait(FillDuration)
                .FailOnDestroyedNullOrForbidden(TargetIndex.B)
                .FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch)
                .WithProgressBarToilDelay(TargetIndex.A);

            Toil start = new Toil();
            start.initAction = () =>
            {
                Pawn donor = Sample == null ? null : Sample.Source;
                Thing dropped;
                if (!KaminoClones.VatFree(Vat) || !KaminoClones.CanClone(donor)
                    || pawn.carryTracker.CarriedThing != Sample
                    || !pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out dropped))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                // The sample is reusable: it is dropped again and a fresh embryo is made from the donor.
                if (!KaminoClones.TryStartEmbryo(Vat, donor, null, false, false))
                {
                    EndJobWith(JobCondition.Incompletable);
                }
            };
            start.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return start;
        }
    }
}
