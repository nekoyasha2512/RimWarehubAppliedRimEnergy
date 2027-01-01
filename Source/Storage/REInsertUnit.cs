using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>由玩家指定，把儲存單元插進驅動陣列。只有殖民者能做。</summary>
    public static class REInsertUnit
    {
        public const int MaxArrays = 5;
        public const int MaxUnits = 8;

        public static bool AllowedPawn(Pawn pawn) => pawn != null && pawn.IsColonistPlayerControlled;

        /// <summary>這個東西不能去的原因，可以時是 null。</summary>
        private static string Blocked(Pawn pawn, Thing thing)
        {
            if (thing.IsForbidden(pawn))
                return "RWARE_ReasonForbidden".Translate();
            if (!pawn.CanReach(thing, PathEndMode.Touch, Danger.Deadly))
                return "RWARE_ReasonUnreachable".Translate();
            return pawn.CanReserve(thing) ? null : (string)"RWARE_ReasonInUse".Translate();
        }

        /// <summary>命令小人插入。不符合條件時回傳 null。</summary>
        public static Job MakeJob(Pawn pawn, Thing unit, Building_REDriveArray array)
        {
            if (!AllowedPawn(pawn) || unit?.TryGetComp<CompREStorageUnit>() == null || array == null || !array.HasFreeSlot)
                return null;
            Job job = JobMaker.MakeJob(REDefOf.RWARE_InsertStorageUnit, unit, array);
            job.count = 1;
            job.playerForced = true;
            return job;
        }

        private static FloatMenuOption Option(string label, Pawn pawn, Thing unit, Building_REDriveArray array, Thing clicked)
        {
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
            {
                Job job = MakeJob(pawn, unit, array);
                if (job != null)
                    pawn.jobs.TryTakeOrderedJob(job, JobTag.MiscWork);
            }), pawn, clicked);
        }

        /// <summary>右鍵儲存單元。</summary>
        public static IEnumerable<FloatMenuOption> OptionsForUnit(Pawn pawn, Thing unit)
        {
            if (!AllowedPawn(pawn))
                yield break;
            string insert = "RWARE_InsertIntoArray".Translate();
            string reason = Blocked(pawn, unit);
            if (reason != null)
            {
                yield return new FloatMenuOption(insert + ": " + reason, null);
                yield break;
            }
            List<Building_REDriveArray> arrays = pawn.Map.listerThings.ThingsOfDef(REDefOf.RWARE_DriveArray).OfType<Building_REDriveArray>()
                .Where(a => a.Faction == pawn.Faction && a.HasFreeSlot && Blocked(pawn, a) == null)
                .OrderBy(a => a.Position.DistanceToSquared(unit.Position)).Take(MaxArrays).ToList();
            if (arrays.Count == 0)
            {
                yield return new FloatMenuOption(insert + ": " + "RWARE_ReasonNoArray".Translate(), null);
                yield break;
            }
            foreach (Building_REDriveArray array in arrays)
            {
                string network = array.Node.Circuit?.Controller?.NetworkName ?? "RimWarehub_NotLinked".Translate();
                yield return Option("RWARE_InsertIntoArrayNamed".Translate(array.LabelCap, network, array.UnitCount, Building_REDriveArray.SlotCount), pawn, unit, array, unit);
            }
        }

        /// <summary>右鍵驅動陣列。</summary>
        public static IEnumerable<FloatMenuOption> OptionsForArray(Pawn pawn, Building_REDriveArray array)
        {
            if (!AllowedPawn(pawn) || array.Faction != pawn.Faction)
                yield break;
            string insert = "RWARE_InsertUnit".Translate();
            string reason = array.HasFreeSlot ? Blocked(pawn, array) : (string)"RWARE_ReasonArrayFull".Translate();
            if (reason != null)
            {
                yield return new FloatMenuOption(insert + ": " + reason, null);
                yield break;
            }
            List<Thing> units = REDigital.UnitDefs.SelectMany(d => pawn.Map.listerThings.ThingsOfDef(d))
                .Where(u => u.Spawned && !u.Position.Fogged(u.Map) && Blocked(pawn, u) == null)
                .OrderBy(u => u.Position.DistanceToSquared(array.Position)).Take(MaxUnits).ToList();
            if (units.Count == 0)
            {
                yield return new FloatMenuOption(insert + ": " + "RWARE_ReasonNoUnit".Translate(), null);
                yield break;
            }
            foreach (Thing unit in units)
                yield return Option("RWARE_InsertUnitNamed".Translate(unit.LabelCap), pawn, unit, array, array);
        }
    }

    public class FloatMenuOptionProvider_REUnits : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Thing clickedThing, FloatMenuContext context)
        {
            Pawn pawn = context.FirstSelectedPawn;
            if (pawn == null)
                return Enumerable.Empty<FloatMenuOption>();
            if (clickedThing is Building_REDriveArray array)
                return REInsertUnit.OptionsForArray(pawn, array);
            return clickedThing.TryGetComp<CompREStorageUnit>() != null ? REInsertUnit.OptionsForUnit(pawn, clickedThing) : Enumerable.Empty<FloatMenuOption>();
        }
    }

    public class JobDriver_InsertStorageUnit : JobDriver
    {
        private Thing Unit => job.GetTarget(TargetIndex.A).Thing;
        private Building_REDriveArray Array => job.GetTarget(TargetIndex.B).Thing as Building_REDriveArray;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return REInsertUnit.AllowedPawn(pawn) && pawn.Reserve(Unit, job, 1, -1, null, errorOnFailed) && pawn.Reserve(Array, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            // 陣列滿了或不見了：工作失敗，手上的單元照原版放下
            this.FailOnDespawnedNullOrForbidden(TargetIndex.B);
            this.FailOn(() => !Array.HasFreeSlot);
            job.count = 1;
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch).FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
            yield return Toils_General.Wait(60, TargetIndex.B).WithProgressBarToilDelay(TargetIndex.B);
            Toil insert = ToilMaker.MakeToil("InsertStorageUnit");
            insert.initAction = () =>
            {
                Thing carried = pawn.carryTracker.CarriedThing;
                if (carried == null || !Array.TryInsert(carried))
                    EndJobWith(JobCondition.Incompletable);
            };
            insert.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return insert;
        }
    }
}
