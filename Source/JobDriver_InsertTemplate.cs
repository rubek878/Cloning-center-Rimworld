using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace KaminoCloning
{
    // A colonist carries a DNA template to the Kamino facility and puts it inside.
    public class JobDriver_InsertTemplate : JobDriver
    {
        private const int InsertDuration = 120;

        private Building_KaminoFacility Facility
        {
            get { return job.GetTarget(TargetIndex.A).Thing as Building_KaminoFacility; }
        }

        private Thing Template
        {
            get { return job.GetTarget(TargetIndex.B).Thing; }
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (Facility == null || Template == null)
            {
                return false;
            }
            if (!pawn.Reserve(Template, job, 1, -1, null, errorOnFailed))
            {
                return false;
            }
            return pawn.Reserve(Facility, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOnDestroyedOrNull(TargetIndex.B);
            job.count = 1;

            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch)
                .FailOnSomeonePhysicallyInteracting(TargetIndex.B);
            yield return Toils_Haul.StartCarryThing(TargetIndex.B, false, false, false, true, false);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Wait(InsertDuration)
                .FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch)
                .WithProgressBarToilDelay(TargetIndex.A);

            Toil insert = new Toil();
            insert.initAction = () =>
            {
                Building_KaminoFacility facility = Facility;
                Thing carried = pawn.carryTracker.CarriedThing;
                if (facility == null || carried == null || !facility.AcceptTemplate(carried))
                {
                    EndJobWith(JobCondition.Incompletable);
                }
            };
            insert.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return insert;
        }
    }
}
