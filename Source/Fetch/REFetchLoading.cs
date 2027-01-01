using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>裝載運輸艙、傳送門與組成旅隊的視窗列出這張地圖上可以取出的 RE 終端的網路裡的數位物品。</summary>
    [HarmonyPatch(typeof(CaravanFormingUtility), nameof(CaravanFormingUtility.AllReachableColonyItems))]
    internal static class Patch_CaravanFormingUtility_AllReachableColonyItems
    {
        private static void Postfix(Map map, List<Thing> __result)
        {
            if (map == null || __result == null)
                return;
            var known = new HashSet<Thing>(__result);
            foreach (Thing thing in LoadableDigital(map))
            {
                if (known.Add(thing))
                    __result.Add(thing);
            }
        }

        internal static IEnumerable<Thing> LoadableDigital(Map map)
        {
            return Building_WarehubTerminal.SpawnedOn(map).OfType<Building_RETerminal>().Where(t => t.HaulDestinationEnabled && t.CanExtract)
                .Select(t => t.NetworkId).Distinct().SelectMany(REDigital.DigitalThings).Where(t => t.GetInnerIfMinified().def.canLoadIntoCaravan);
        }
    }

    // ───────── 運輸艙與傳送門 ─────────

    /// <summary>運輸艙與傳送門共用：待裝清單裡還有哪些可以從終端取。</summary>
    internal static class REContainerLoading
    {
        internal static bool vanillaStarting;

        private static TransferableOneWay RowOf(Thing thing, List<TransferableOneWay> rows)
            => TransferableUtility.TransferableMatchingDesperate(thing, rows, TransferAsOneMode.PodsOrCaravanPacking);

        /// <summary>還要裝、而且別人沒有正在搬或取的數量。</summary>
        private static int Left(Pawn pawn, Thing container, List<TransferableOneWay> rows, TransferableOneWay row)
        {
            int left = row.CountToTransfer;
            foreach (Pawn other in container.Map.mapPawns.AllPawnsSpawned)
            {
                if (other == pawn || !(other.jobs?.curDriver is JobDriver_HaulToContainer driver) || driver.Container != container || driver.ThingToCarry == null)
                    continue;
                int count = driver is JobDriver_HaulToTransporter pod ? pod.initialCount : driver is JobDriver_HaulToPortal portal ? portal.initialCount : 0;
                if (count > 0 && RowOf(driver.ThingToCarry, rows) == row)
                    left -= count;
            }
            return left - Incoming(pawn, container, rows, row);
        }

        /// <summary>這座容器有沒有人正經由終端取東西過來，包含已經拿在手上的。</summary>
        private static IEnumerable<Job> FetchJobsFor(Thing container, Pawn except)
        {
            return container.Map.mapPawns.AllPawnsSpawned.Where(p => p != except && REFetch.IsFetchJob(p.CurJob) && p.CurJob.targetC.Thing == container
                && p.CurJob.targetB.Thing != null).Select(p => p.CurJob);
        }

        internal static bool AnyIncoming(Thing container) => container.Spawned && FetchJobsFor(container, null).Any();

        internal static int Incoming(Pawn pawn, Thing container, List<TransferableOneWay> rows, TransferableOneWay row)
            => FetchJobsFor(container, pawn).Where(j => RowOf(j.targetB.Thing, rows) == row).Sum(j => j.count);

        internal static bool TryFind(Pawn pawn, Thing container, List<TransferableOneWay> rows, out FetchPick pick, out int count)
        {
            pick = default;
            count = 0;
            if (rows == null || container?.Map == null || !REFetch.Ready(pawn))
                return false;
            foreach (TransferableOneWay row in rows)
            {
                if (!row.HasAnyThing || row.AnyThing is Pawn || row.CountToTransfer <= 0)
                    continue;
                int left = Left(pawn, container, rows, row);
                if (left <= 0)
                    continue;
                if (!REFetch.TryFindBest(pawn, t => row.things.Contains(t) || TransferableUtility.TransferAsOne(row.AnyThing, t, TransferAsOneMode.PodsOrCaravanPacking), out pick, null, container.Position))
                    continue;
                count = Mathf.Min(left, pick.available, pawn.carryTracker.MaxStackSpaceEver(pick.thing.def));
                if (count > 0)
                    return true;
            }
            pick = default;
            return false;
        }

        /// <summary>原版「找要裝的東西」的結果：扣掉別人正經由終端取來的，找不到實體的就改給數位的。</summary>
        internal static void Find(Pawn pawn, Thing container, List<TransferableOneWay> rows, ref ThingCount result)
        {
            if (result.Thing != null)
            {
                Thing found = result.Thing;
                TransferableOneWay row = rows?.FirstOrDefault(r => r.things.Contains(found));
                int incoming = row == null ? 0 : Incoming(pawn, container, rows, row);
                if (incoming > 0)
                {
                    int count = Mathf.Min(result.Count, row.CountToTransfer - incoming);
                    result = count > 0 ? new ThingCount(found, count) : default;
                }
                return;
            }
            // 原版搬運工作開始時不給數位的，否則會直接從儲存單元拿走
            if (!vanillaStarting && TryFind(pawn, container, rows, out FetchPick pick, out int digital))
                result = new ThingCount(pick.thing, digital);
        }

        /// <summary>要裝的是數位物品時換成取用工作。</summary>
        internal static void Convert(Pawn pawn, Thing container, List<TransferableOneWay> rows, Thing found, ref Job result)
        {
            if (found != null && REFetch.IsDigital(found) && TryFind(pawn, container, rows, out FetchPick pick, out int count))
                result = REFetch.MakeJob(pick, REDefOf.RWARE_FetchToTransporter, count, container) ?? result;
        }
    }

    [HarmonyPatch(typeof(LoadTransportersJobUtility))]
    internal static class Patch_LoadTransportersJobUtility
    {
        [HarmonyPatch(nameof(LoadTransportersJobUtility.FindThingToLoad)), HarmonyPostfix]
        private static void Find(Pawn p, CompTransporter transporter, ref ThingCount __result)
        {
            if (transporter?.parent?.Map != null)
                REContainerLoading.Find(p, transporter.parent, transporter.leftToLoad, ref __result);
        }

        [HarmonyPatch(nameof(LoadTransportersJobUtility.JobOnTransporter)), HarmonyPostfix]
        private static void Convert(Pawn p, CompTransporter transporter, ref Job __result)
        {
            if (transporter?.parent?.Map != null)
                REContainerLoading.Convert(p, transporter.parent, transporter.leftToLoad, LoadTransportersJobUtility.FindThingToLoad(p, transporter).Thing, ref __result);
        }
    }

    [HarmonyPatch(typeof(EnterPortalUtility))]
    internal static class Patch_EnterPortalUtility
    {
        [HarmonyPatch(nameof(EnterPortalUtility.FindThingToLoad)), HarmonyPostfix]
        private static void Find(Pawn p, MapPortal portal, ref ThingCount __result)
        {
            if (portal?.Map != null)
                REContainerLoading.Find(p, portal, portal.leftToLoad, ref __result);
        }

        [HarmonyPatch(nameof(EnterPortalUtility.JobOnPortal)), HarmonyPostfix]
        private static void Convert(Pawn p, MapPortal portal, ref Job __result)
        {
            if (portal?.Map != null)
                REContainerLoading.Convert(p, portal, portal.leftToLoad, EnterPortalUtility.FindThingToLoad(p, portal).Thing, ref __result);
        }
    }

    /// <summary>最後一批正在取來的路上時，原版會誤以為沒有人能繼續裝而跳出訊息。</summary>
    [HarmonyPatch]
    internal static class Patch_AnyPawnCanLoadAnythingNow
    {
        [HarmonyPatch(typeof(MapPortal), nameof(MapPortal.AnyPawnCanLoadAnythingNow), MethodType.Getter), HarmonyPostfix]
        private static void Portal(MapPortal __instance, ref bool __result)
            => __result = __result || __instance.LoadInProgress && REContainerLoading.AnyIncoming(__instance);

        [HarmonyPatch(typeof(CompTransporter), nameof(CompTransporter.AnyPawnCanLoadAnythingNow), MethodType.Getter), HarmonyPostfix]
        private static void Transporter(CompTransporter __instance, ref bool __result)
            => __result = __result || __instance.AnythingLeftToLoad && REContainerLoading.AnyIncoming(__instance.parent);
    }

    [HarmonyPatch(typeof(JobDriver_HaulToTransporter), nameof(JobDriver_HaulToTransporter.Notify_Starting))]
    internal static class Patch_JobDriver_HaulToTransporter
    {
        private static bool Prefix(JobDriver_HaulToTransporter __instance)
        {
            // 開始前運輸艙就被拆掉或發射了：原版會因為沒有地圖而出錯，跳過後工作會自己結束
            if (__instance.Container?.Map == null)
                return false;
            REContainerLoading.vanillaStarting = true;
            return true;
        }

        private static void Finalizer() => REContainerLoading.vanillaStarting = false;
    }

    [HarmonyPatch(typeof(JobDriver_HaulToPortal), nameof(JobDriver_HaulToPortal.Notify_Starting))]
    internal static class Patch_JobDriver_HaulToPortal
    {
        private static bool Prefix(JobDriver_HaulToPortal __instance)
        {
            if (__instance.MapPortal?.Map == null)
                return false;
            REContainerLoading.vanillaStarting = true;
            return true;
        }

        private static void Finalizer() => REContainerLoading.vanillaStarting = false;
    }

    // ───────── 旅隊 ─────────

    internal static class RECaravanLoading
    {
        internal static bool TryFind(Pawn pawn, Lord lord, out FetchPick pick, out int count)
        {
            pick = default;
            count = 0;
            if (!(lord?.LordJob is LordJob_FormAndSendCaravan caravan) || !REFetch.Ready(pawn))
                return false;
            foreach (TransferableOneWay row in caravan.transferables)
            {
                if (!row.HasAnyThing || row.AnyThing is Pawn)
                    continue;
                bool Match(Thing t) => row.things.Contains(t) || TransferableUtility.TransferAsOne(row.AnyThing, t, TransferAsOneMode.PodsOrCaravanPacking);
                int left = GatherItemsForCaravanUtility.CountLeftToTransfer(pawn, row, lord) - IncomingFor(lord, Match, pawn);
                if (left <= 0 || !REFetch.TryFindBest(pawn, Match, out pick))
                    continue;
                count = Mathf.Min(left, pick.available, pick.thing.def.stackLimit);
                if (count > 0)
                    return true;
            }
            pick = default;
            return false;
        }

        private static int IncomingFor(Lord lord, System.Func<Thing, bool> match, Pawn except)
        {
            return lord.Map.mapPawns.AllPawnsSpawned.Where(p => p != except && p.CurJob?.def == REDefOf.RWARE_FetchToCaravan && p.CurJob.lord == lord
                && p.CurJob.targetB.Thing is Thing t && match(t)).Sum(p => p.CurJob.count);
        }

        /// <summary>取出放進背包後，扣掉待帶的數量。</summary>
        internal static void Notify_Fetched(Job job, Thing piece, int count)
        {
            if (!(job.lord?.LordJob is LordJob_FormAndSendCaravan caravan))
                return;
            TransferableOneWay row = TransferableUtility.TransferableMatchingDesperate(piece, caravan.transferables, TransferAsOneMode.PodsOrCaravanPacking);
            if (row == null)
                return;
            row.AdjustTo(Mathf.Max(row.CountToTransfer - count, 0));
            if (!row.things.Contains(piece))
                row.things.Add(piece);
        }
    }

    [HarmonyPatch(typeof(JobGiver_PrepareCaravan_GatherItems), "TryGiveJob")]
    internal static class Patch_JobGiver_PrepareCaravan_GatherItems
    {
        private static void Postfix(Pawn pawn, ref Job __result)
        {
            if (__result != null)
                return;
            Lord lord = pawn.GetLord();
            if (!RECaravanLoading.TryFind(pawn, lord, out FetchPick pick, out int count))
                return;
            __result = REFetch.MakeJob(pick, REDefOf.RWARE_FetchToCaravan, count);
            if (__result != null)
                __result.lord = lord;
        }
    }
}
