using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>一次取用的選擇：哪一疊數位物品、經由哪座終端。無線取用時終端是 null。</summary>
    public struct FetchPick
    {
        public Thing thing;
        public Building_RETerminal terminal;
        public int network;
        public float score;
        public int available;

        public bool Found => thing != null;
        public bool Wireless => terminal == null;
    }

    /// <summary>
    /// 小人主動從 RE 網路取用數位物品。要拿什麼、拿多少照原版的規則，這裡只決定「從終端拿是不是比較好或比較近」。
    /// 走到終端才真的取出。數位物品絕不能留在原版的工作裡：原版會直接從儲存單元拿走，繞過終端。
    /// </summary>
    public static class REFetch
    {
        public const int WaitTicks = 30;

        private class Reservation
        {
            public Pawn pawn;
            public Job job;
        }

        private static readonly Dictionary<int, Reservation> reservations = new Dictionary<int, Reservation>();
        private static readonly Dictionary<int, (int tick, FetchPick pick)> remembered = new Dictionary<int, (int, FetchPick)>();
        private static readonly Dictionary<int, List<Building_RETerminal>> terminals = new Dictionary<int, List<Building_RETerminal>>();
        private static readonly Dictionary<(int pawn, ThingDef def), int> availableCounts = new Dictionary<(int, ThingDef), int>();
        private static int cacheTick = -1;
        private static int cacheVersion = -1;

        /// <summary>除錯計數，不存檔。</summary>
        public static int fetched;

        internal static void Reset()
        {
            reservations.Clear();
            remembered.Clear();
            ClearCache();
        }

        internal static void ClearCache()
        {
            terminals.Clear();
            availableCounts.Clear();
            cacheTick = -1;
        }

        private static void CheckCache()
        {
            int now = Find.TickManager.TicksGame;
            if (cacheTick == now && cacheVersion == REDigital.Version && !Find.TickManager.Paused)
                return;
            terminals.Clear();
            availableCounts.Clear();
            cacheTick = now;
            cacheVersion = REDigital.Version;
        }

        // ───────── 誰、從哪裡 ─────────

        /// <summary>自己陣營、沒倒下、沒精神崩潰、不是囚犯、拿得起東西。</summary>
        public static bool Ready(Pawn pawn)
        {
            return pawn != null && pawn.Spawned && pawn.Faction == Faction.OfPlayer && !pawn.Downed && !pawn.InMentalState && !pawn.IsPrisoner
                && pawn.inventory != null && pawn.carryTracker != null && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation);
        }

        internal static bool TerminalUsable(Pawn pawn, Building_RETerminal terminal)
        {
            return terminal != null && terminal.Spawned && terminal.Map == pawn.Map && terminal.Faction == pawn.Faction && terminal.HaulDestinationEnabled
                && terminal.CanExtract && terminal.AllowsUser(pawn) && !terminal.IsForbidden(pawn);
        }

        /// <summary>小人現在能用的 RE 終端，近的在前。</summary>
        public static List<Building_RETerminal> UsableTerminals(Pawn pawn)
        {
            CheckCache();
            if (!terminals.TryGetValue(pawn.thingIDNumber, out List<Building_RETerminal> list))
            {
                list = Building_WarehubTerminal.SpawnedOn(pawn.Map).OfType<Building_RETerminal>()
                    .Where(t => TerminalUsable(pawn, t) && pawn.CanReach(t, PathEndMode.Touch, Danger.Some))
                    .OrderBy(t => t.Position.DistanceToSquared(pawn.Position)).ToList();
                terminals.Add(pawn.thingIDNumber, list);
            }
            return list;
        }

        /// <summary>小人能取用的網路與要用的終端。無線的在最前面。</summary>
        private static List<(int network, Building_RETerminal terminal)> Sources(Pawn pawn, IntVec3 dest)
        {
            var result = new List<(int, Building_RETerminal)>();
            int wireless = REWireless.UsableNet(pawn);
            if (wireless > 0)
                result.Add((wireless, null));
            foreach (IGrouping<int, Building_RETerminal> group in UsableTerminals(pawn).GroupBy(t => t.NetworkId))
            {
                if (group.Key != wireless)
                    result.Add((group.Key, group.MinBy(t => Straight(pawn.Position, t.Position, dest))));
            }
            return result;
        }

        internal static bool AnySource(Pawn pawn) => REWireless.UsableNet(pawn) > 0 || UsableTerminals(pawn).Count > 0;

        // ───────── 數位預約 ─────────

        public static bool IsFetchJob(Job job) => job != null && typeof(JobDriver_REFetch).IsAssignableFrom(job.def.driverClass);

        internal static void Reserve(Pawn pawn, Job job) => reservations[pawn.thingIDNumber] = new Reservation { pawn = pawn, job = job };

        internal static void Release(Pawn pawn) => reservations.Remove(pawn.thingIDNumber);

        /// <summary>進行中、還沒取出的取用工作。工作已經不在進行的自動失效。</summary>
        private static IEnumerable<Reservation> Active(Pawn except)
        {
            foreach (Reservation reservation in reservations.Values)
            {
                if (reservation.pawn != except && reservation.pawn.CurJob == reservation.job && !reservation.pawn.Dead)
                    yield return reservation;
            }
        }

        public static int ReservationCount => Active(null).Count();

        public static int Unreserved(Thing thing, Pawn forPawn = null)
        {
            int count = thing.stackCount;
            foreach (Reservation reservation in Active(forPawn))
            {
                if (reservation.job.targetB.Thing == thing)
                    count -= reservation.job.count;
            }
            return Mathf.Max(0, count);
        }

        /// <summary>別人正在為這個目標取用的數量。</summary>
        internal static int IncomingFor(Thing target, Func<Thing, bool> match, Pawn except)
        {
            return Active(except).Where(r => r.job.targetC.Thing == target && r.job.targetB.Thing != null && match(r.job.targetB.Thing)).Sum(r => r.job.count);
        }

        // ───────── 找物品 ─────────

        public static bool IsDigital(Thing thing) => CompREStorageUnit.Of(thing) != null;

        /// <summary>小人能取用的數位物品裡，分數最高的。同分時無線優先，再來是數量多的那疊。</summary>
        public static bool TryFindBest(Pawn pawn, Func<Thing, bool> validator, out FetchPick best, Func<Thing, float> score = null, IntVec3? dest = null)
        {
            best = default;
            if (!Ready(pawn) || !AnySource(pawn))
                return false;
            foreach ((int network, Building_RETerminal terminal) in Sources(pawn, dest ?? IntVec3.Invalid))
            {
                foreach (Thing thing in REDigital.DigitalThings(network))
                {
                    if (!validator(thing))
                        continue;
                    int available = Unreserved(thing, pawn);
                    if (available <= 0)
                        continue;
                    float value = score?.Invoke(thing) ?? 0f;
                    bool better = !best.Found || value > best.score + 0.0001f
                        || Mathf.Abs(value - best.score) <= 0.0001f && best.network == network && available > best.available;
                    if (better)
                        best = new FetchPick { thing = thing, terminal = terminal, network = network, score = value, available = available };
                }
            }
            return best.Found;
        }

        /// <summary>小人能經由終端取用的數量。</summary>
        public static int AvailableCount(Pawn pawn, ThingDef def)
        {
            if (!Ready(pawn))
                return 0;
            CheckCache();
            var key = (pawn.thingIDNumber, def);
            if (availableCounts.TryGetValue(key, out int count))
                return count;
            foreach ((int network, Building_RETerminal _) in Sources(pawn, IntVec3.Invalid))
                count += REDigital.DigitalThings(network).Where(t => t.def == def).Sum(t => Unreserved(t, pawn));
            availableCounts[key] = count;
            return count;
        }

        // ───────── 比較路程 ─────────

        private static float Straight(IntVec3 from, IntVec3 via, IntVec3 dest) => from.DistanceTo(via) + (dest.IsValid ? via.DistanceTo(dest) : 0f);

        /// <summary>
        /// 從終端拿比去拿實體物品近嗎。沒有實體物品時一定是；實體物品在自己身上時一定不是；一樣近時用實體的。
        /// 直線距離差很多時不尋路。
        /// </summary>
        public static bool TerminalCloser(Pawn pawn, Building_RETerminal terminal, Thing physical, IntVec3? destination = null)
        {
            if (physical == null)
                return true;
            if (!physical.Spawned && ThingOwnerUtility.GetFirstSpawnedParentThing(physical) == pawn)
                return false;
            IntVec3 there = physical.PositionHeld;
            if (terminal == null)
                return there.DistanceTo(pawn.Position) > 1.5f;
            IntVec3 dest = destination ?? IntVec3.Invalid;
            float viaTerminal = Straight(pawn.Position, terminal.Position, dest);
            float viaThing = Straight(pawn.Position, there, dest);
            if (viaTerminal * 2f + 10f < viaThing)
                return true;
            if (viaThing * 2f + 10f < viaTerminal)
                return false;
            float terminalCost = WarehubRoute.Cost(pawn, pawn.Position, terminal.Position) + WaitTicks;
            float thingCost = WarehubRoute.Cost(pawn, pawn.Position, there);
            if (dest.IsValid)
            {
                terminalCost += WarehubRoute.Cost(pawn, terminal.Position, dest);
                thingCost += WarehubRoute.Cost(pawn, there, dest);
            }
            return terminalCost < thingCost;
        }

        /// <summary>數位的比原版選到的好嗎：分數差超過 margin 時分數高的贏，否則比路程。</summary>
        internal static bool Better(Pawn pawn, FetchPick pick, Thing physical, float physicalScore, float margin, IntVec3? dest)
        {
            if (!pick.Found)
                return false;
            if (physical == null)
                return true;
            if (pick.score > physicalScore + margin)
                return true;
            return pick.score >= physicalScore - margin && TerminalCloser(pawn, pick.terminal, physical, dest);
        }

        // ───────── 數位代表物 ─────────

        internal static void RememberPick(Pawn pawn, FetchPick pick) => remembered[pawn.thingIDNumber] = (Find.TickManager.TicksGame, pick);

        internal static bool Recall(Pawn pawn, Thing thing, out FetchPick pick)
        {
            pick = default;
            if (pawn == null || !remembered.TryGetValue(pawn.thingIDNumber, out (int tick, FetchPick pick) hit) || hit.tick != Find.TickManager.TicksGame || hit.pick.thing != thing)
                return false;
            pick = hit.pick;
            return true;
        }

        /// <summary>原版「找物品」的結果：數位的比較好時換成數位代表物，並記下要用哪座終端。</summary>
        internal static Thing ProxyIfBetter(Pawn pawn, Thing physical, Func<Thing, bool> validator, Func<Thing, float> score = null, IntVec3? dest = null, float margin = 0.0001f)
        {
            if (physical != null && IsDigital(physical))
                return physical;
            if (!TryFindBest(pawn, validator, out FetchPick pick, score, dest))
                return physical;
            float physicalScore = physical != null && score != null ? score(physical) : 0f;
            if (!Better(pawn, pick, physical, physicalScore, margin, dest))
                return physical;
            RememberPick(pawn, pick);
            return pick.thing;
        }

        /// <summary>原版「建立工作」的結果：目標是數位代表物時換成取用工作。換不掉就取消，不讓帶著數位物品的原版工作流出去。</summary>
        internal static Job ConvertJob(Pawn pawn, Job job, TargetIndex index, JobDef fetch, int count, Thing followUp = null, WorkGiverDef workGiver = null)
        {
            Thing thing = job?.GetTarget(index).Thing;
            if (thing == null || !IsDigital(thing))
                return job;
            if (!Ready(pawn) || !Recall(pawn, thing, out FetchPick pick))
                return null;
            Job converted = MakeJob(pick, fetch, count, followUp, workGiver);
            if (converted != null)
                converted.ingestTotalCount = job.ingestTotalCount;
            return converted;
        }

        internal static Job MakeJob(FetchPick pick, JobDef def, int count, Thing followUp = null, WorkGiverDef workGiver = null)
        {
            count = Mathf.Min(count, pick.available);
            if (!pick.Found || count <= 0)
                return null;
            Job job = JobMaker.MakeJob(def);
            job.targetA = pick.terminal != null ? (LocalTargetInfo)pick.terminal : LocalTargetInfo.Invalid;
            job.targetB = pick.thing;
            job.targetC = followUp != null ? (LocalTargetInfo)followUp : LocalTargetInfo.Invalid;
            job.count = count;
            job.workGiverDef = workGiver;
            return job;
        }

        // ───────── 取出 ─────────

        /// <summary>從網路拿出最多 count 個，優先拿代表物那疊。拿不到是 null。</summary>
        internal static Thing Take(int network, Thing representative, int count, Pawn pawn)
        {
            if (representative == null || count <= 0)
                return null;
            Thing result = null;
            count = Mathf.Min(count, representative.def.stackLimit);
            foreach (Thing held in REDigital.DigitalThings(network).Where(t => t == representative || t.def == representative.def && t.CanStackWith(representative))
                .OrderByDescending(t => t == representative).ToList())
            {
                int missing = count - (result?.stackCount ?? 0);
                if (missing <= 0)
                    break;
                int wanted = Mathf.Min(missing, Unreserved(held, pawn));
                Thing piece = CompREStorageUnit.Of(held)?.TakeOut(held, wanted);
                if (piece == null)
                    continue;
                if (result == null)
                    result = piece;
                else if (!result.TryAbsorbStack(piece, true))
                    REPlace.Near(piece, pawn.Position, pawn.Map, false, null);
            }
            if (result != null)
                fetched++;
            return result;
        }
    }

    /// <summary>
    /// 取用工作：A = 終端（無線時無效）、B = 數位代表物、C = 之後要用在誰身上。
    /// 走到終端 → 半秒 → 取出放背包或手上 → 接著做原本要做的事。
    /// </summary>
    public class JobDriver_REFetch : JobDriver
    {
        private int network;
        private bool taken;
        private string itemLabel;

        private Building_RETerminal Terminal => job.targetA.Thing as Building_RETerminal;
        private bool Wireless => !job.targetA.IsValid;
        private Thing FollowUp => job.targetC.Thing;

        private bool InHands => job.def == REDefOf.RWARE_FetchToHands || job.def == REDefOf.RWARE_FetchToRefuel || job.def == REDefOf.RWARE_FetchToReload
            || job.def == REDefOf.RWARE_FetchToTransporter;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref network, "rwareNetwork");
            Scribe_Values.Look(ref taken, "rwareTaken");
            Scribe_Values.Look(ref itemLabel, "rwareItemLabel");
        }

        public override string GetReport()
        {
            string label = itemLabel ?? job.targetB.Thing?.LabelNoCount ?? "";
            return (Wireless ? "RWARE_FetchReportWireless" : "RWARE_FetchReport").Translate(label, job.count);
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (job.def == REDefOf.RWARE_FetchToRefuel && !pawn.Reserve(job.targetC, job, 1, -1, null, errorOnFailed))
                return false;
            Thing thing = job.targetB.Thing;
            if (thing == null || !REFetch.IsDigital(thing) || REFetch.Unreserved(thing, pawn) <= 0)
                return false;
            network = Wireless ? REWireless.UsableNet(pawn) : Terminal?.NetworkId ?? 0;
            itemLabel = thing.LabelNoCount;
            REFetch.Reserve(pawn, job);
            return network > 0;
        }

        private bool SourceLost() => !taken && (Wireless ? REWireless.UsableNet(pawn) != network : !REFetch.TerminalUsable(pawn, Terminal) || Terminal.NetworkId != network);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            if (!taken)
                REFetch.Reserve(pawn, job);
            AddFinishAction(_ => REFetch.Release(pawn));
            this.FailOn(SourceLost);
            if (!Wireless)
                yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Wireless ? Toils_General.Wait(REFetch.WaitTicks) : Toils_General.Wait(REFetch.WaitTicks, TargetIndex.A);
            yield return TakeToil();
            JobDef def = job.def;
            if (def == REDefOf.RWARE_FetchToRefuel)
            {
                this.FailOn(() => taken && FollowUp.DestroyedOrNull());
                yield return Toils_Goto.GotoThing(TargetIndex.C, PathEndMode.Touch).FailOnDespawnedNullOrForbidden(TargetIndex.C);
                yield return Toils_General.Wait(240, TargetIndex.C).FailOnDespawnedNullOrForbidden(TargetIndex.C).WithProgressBarToilDelay(TargetIndex.C);
                yield return Do("RERefuel", () =>
                {
                    if (pawn.carryTracker.CarriedThing != null)
                        FollowUp.TryGetComp<CompRefuelable>()?.Refuel(new List<Thing> { pawn.carryTracker.CarriedThing });
                });
            }
            else if (def == REDefOf.RWARE_FetchToWear)
            {
                Toil wait = Toils_General.Wait(60);
                wait.initAction = () => pawn.pather.StopDead();
                wait.AddPreInitAction(() => wait.defaultDuration = WearTicks());
                yield return wait;
                yield return Do("REWear", () =>
                {
                    if (!(job.targetB.Thing is Apparel apparel) || !pawn.inventory.innerContainer.Contains(apparel) || !ApparelUtility.HasPartsToWear(pawn, apparel.def))
                    {
                        EndJobWith(JobCondition.Incompletable);
                        return;
                    }
                    pawn.inventory.innerContainer.Remove(apparel);
                    pawn.apparel.Wear(apparel);
                });
            }
            else if (def == REDefOf.RWARE_FetchToReload)
            {
                Toil wait = Toils_General.Wait(60);
                wait.AddPreInitAction(() => wait.defaultDuration = Reloadable()?.BaseReloadTicks ?? 1);
                yield return wait;
                yield return Do("REReload", () =>
                {
                    RimWorld.Utility.IReloadableComp comp = Reloadable();
                    if (comp == null || pawn.carryTracker.CarriedThing == null || RimWorld.Utility.ReloadableUtility.OwnerOf(comp) != pawn)
                        EndJobWith(JobCondition.Incompletable);
                    else
                        comp.ReloadFrom(pawn.carryTracker.CarriedThing);
                });
            }
            else if (def == REDefOf.RWARE_FetchToTransporter)
            {
                yield return Toils_Goto.GotoThing(TargetIndex.C, PathEndMode.Touch).FailOnDespawnedOrNull(TargetIndex.C);
                yield return Toils_Haul.DepositHauledThingInContainer(TargetIndex.C, TargetIndex.None);
            }
            else
            {
                yield return Do("REFollowUp", QueueFollowUp);
            }
        }

        private static Toil Do(string name, Action action)
        {
            Toil toil = ToilMaker.MakeToil(name);
            toil.initAction = action;
            toil.defaultCompleteMode = ToilCompleteMode.Instant;
            return toil;
        }

        private RimWorld.Utility.IReloadableComp Reloadable()
        {
            var gear = FollowUp as ThingWithComps;
            return gear?.AllComps.OfType<RimWorld.Utility.IReloadableComp>().FirstOrDefault();
        }

        private int WearTicks()
        {
            if (!(job.targetB.Thing is Apparel apparel))
                return 1;
            float delay = apparel.GetStatValue(StatDefOf.EquipDelay);
            foreach (Apparel worn in pawn.apparel.WornApparel)
            {
                if (!ApparelUtility.CanWearTogether(apparel.def, worn.def, pawn.RaceProps.body))
                    delay += worn.GetStatValue(StatDefOf.EquipDelay);
            }
            return Mathf.Max(1, (int)(delay * 60f));
        }

        private Toil TakeToil()
        {
            return Do("RETakeFromNetwork", () =>
            {
                int count = job.count;
                if (InHands)
                {
                    if (pawn.carryTracker.CarriedThing != null)
                        pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out Thing _);
                    count = Mathf.Min(count, pawn.carryTracker.MaxStackSpaceEver(job.targetB.Thing.def));
                }
                Thing piece = REFetch.Take(network, job.targetB.Thing, count, pawn);
                REFetch.Release(pawn);
                if (piece == null)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                taken = true;
                int got = piece.stackCount;
                ThingOwner owner = InHands ? (ThingOwner)pawn.carryTracker.innerContainer : pawn.inventory.innerContainer;
                // 衣服不能和背包裡的合併，其他的合併後改指向背包裡的那一疊
                Thing sample = null;
                if (job.def != REDefOf.RWARE_FetchToWear && !InHands)
                    sample = owner.FirstOrDefault(t => t.stackCount + got <= t.def.stackLimit && t.CanStackWith(piece));
                if (sample != null && sample.TryAbsorbStack(piece, true))
                    piece = sample;
                else if (!owner.TryAdd(piece, false))
                {
                    REPlace.Near(piece, pawn.Position, pawn.Map, false, null);
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                if (InHands)
                    pawn.Drawer.renderer.SetAllGraphicsDirty();
                job.targetB = piece;
                job.count = got;
            });
        }

        /// <summary>東西到手了，接著做原本的工作，排在佇列最前面。</summary>
        private void QueueFollowUp()
        {
            Thing piece = job.targetB.Thing;
            Job next = null;
            if (job.def == REDefOf.RWARE_FetchToIngest)
            {
                next = JobMaker.MakeJob(JobDefOf.Ingest, piece);
                next.count = job.count;
                next.ingestTotalCount = job.ingestTotalCount;
            }
            else if (job.def == REDefOf.RWARE_FetchToFeedBaby)
            {
                if (FollowUp is Pawn baby && !baby.Dead)
                    next = ChildcareUtility.MakeBottlefeedJob(baby, piece);
            }
            else if (job.def == REDefOf.RWARE_FetchToCaravan)
            {
                RECaravanLoading.Notify_Fetched(job, piece, job.count);
            }
            else if (FollowUp != null && !FollowUp.Destroyed && job.workGiverDef?.Worker is WorkGiver_Scanner scanner && scanner.HasJobOnThing(pawn, FollowUp, job.playerForced))
            {
                next = scanner.JobOnThing(pawn, FollowUp, job.playerForced);
                if (next != null)
                    next.workGiverDef = job.workGiverDef;
            }
            if (next == null || REFetch.IsFetchJob(next))
                return;
            next.playerForced = job.playerForced;
            pawn.jobs.jobQueue.EnqueueFirst(next, job.workGiverDef?.tagToGive ?? JobTag.Misc);
        }
    }
}
