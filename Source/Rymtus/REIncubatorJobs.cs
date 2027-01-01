using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>裝料：手上拿著的 → 地圖上的 → 經由 RE 終端從數位儲存取。原胚優先。</summary>
    public class WorkGiver_FillIncubator : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForDef(REDefOf.RWARE_CrystalIncubator);

        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false) => JobFor(pawn, t, forced) != null;

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false) => JobFor(pawn, t, forced);

        private Job JobFor(Pawn pawn, Thing t, bool forced)
        {
            if (!(t is Building_RECrystalIncubator incubator) || incubator.SpaceLeft <= 0 || t.IsForbidden(pawn) || t.IsBurning() || t.Faction != pawn.Faction)
                return null;
            if (!pawn.CanReserve(t, 1, -1, null, forced) || pawn.Map.designationManager.DesignationOn(t, DesignationDefOf.Deconstruct) != null)
                return null;
            Thing carried = pawn.carryTracker.CarriedThing;
            if (carried != null && incubator.Accepts(carried.def))
                return Fill(incubator, carried);
            foreach (ThingDef def in new[] { REDefOf.RWARE_RymtusEmbryo, REDefOf.RWARE_RymtusFlawed })
            {
                if (!incubator.Accepts(def))
                    continue;
                Thing found = GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForDef(def), PathEndMode.ClosestTouch,
                    TraverseParms.For(pawn), 9999f, x => !x.IsForbidden(pawn) && pawn.CanReserve(x));
                if (REFetch.TryFindBest(pawn, x => x.def == def, out FetchPick pick, null, t.Position) && REFetch.Better(pawn, pick, found, 0f, 0f, t.Position))
                    return REFetch.MakeJob(pick, REDefOf.RWARE_FetchToHands, incubator.SpaceLeft, t, this.def);
                if (found != null)
                    return Fill(incubator, found);
            }
            JobFailReason.Is("RWARE_NoCrystalMaterial".Translate());
            return null;
        }

        private static Job Fill(Building_RECrystalIncubator incubator, Thing material)
        {
            Job job = JobMaker.MakeJob(REDefOf.RWARE_FillIncubator, incubator, material);
            job.count = Mathf.Min(incubator.SpaceLeft, material.stackCount);
            return job;
        }
    }

    public class JobDriver_FillIncubator : JobDriver
    {
        private Building_RECrystalIncubator Incubator => job.GetTarget(TargetIndex.A).Thing as Building_RECrystalIncubator;

        private bool Holding => pawn.carryTracker.CarriedThing != null && pawn.carryTracker.CarriedThing == job.GetTarget(TargetIndex.B).Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed) && (Holding || pawn.Reserve(job.targetB, job, 1, -1, null, errorOnFailed));
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOnBurningImmobile(TargetIndex.A);
            this.FailOn(() => Incubator.SpaceLeft <= 0);
            Toil toIncubator = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_Jump.JumpIf(toIncubator, () => Holding);
            Toil count = ToilMaker.MakeToil("CountMaterial");
            count.initAction = () => job.count = Incubator.SpaceLeft;
            yield return count;
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch).FailOnDespawnedNullOrForbidden(TargetIndex.B).FailOnSomeonePhysicallyInteracting(TargetIndex.B);
            yield return Toils_Haul.StartCarryThing(TargetIndex.B);
            yield return toIncubator;
            yield return Toils_General.Wait(200, TargetIndex.A).WithProgressBarToilDelay(TargetIndex.A);
            Toil fill = ToilMaker.MakeToil("FillIncubator");
            fill.initAction = () =>
            {
                Thing carried = pawn.carryTracker.CarriedThing;
                if (carried == null || !Incubator.Accepts(carried.def) || Incubator.Add(carried) <= 0)
                    EndJobWith(JobCondition.Incompletable);
            };
            fill.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return fill;
        }
    }

    public class WorkGiver_HarvestIncubator : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForDef(REDefOf.RWARE_CrystalIncubator);

        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override bool ShouldSkip(Pawn pawn, bool forced = false)
            => !pawn.Map.listerThings.ThingsOfDef(REDefOf.RWARE_CrystalIncubator).Any(t => t is Building_RECrystalIncubator incubator && incubator.Grown);

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
            => t is Building_RECrystalIncubator incubator && incubator.Grown && !t.IsBurning() && !t.IsForbidden(pawn) && pawn.CanReserve(t, 1, -1, null, forced);

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false) => JobMaker.MakeJob(REDefOf.RWARE_HarvestIncubator, t);
    }

    public class JobDriver_HarvestIncubator : JobDriver
    {
        private Building_RECrystalIncubator Incubator => job.GetTarget(TargetIndex.A).Thing as Building_RECrystalIncubator;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOnBurningImmobile(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Wait(200, TargetIndex.A).FailOn(() => !Incubator.Grown).WithProgressBarToilDelay(TargetIndex.A);
            Toil harvest = ToilMaker.MakeToil("HarvestIncubator");
            harvest.initAction = () =>
            {
                foreach (Thing product in Incubator.Harvest())
                    GenPlace.TryPlaceThing(product, pawn.Position, Map, ThingPlaceMode.Near);
            };
            harvest.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return harvest;
        }
    }
}
