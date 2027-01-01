using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWarehub.API;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>
    /// 商人可以直接買賣數位物品。軌道商船照本體的規則（控制器在通電的信標範圍內，或有發信器）；
    /// 走路來的商人要走得到這個網路在同一張地圖上的 RE 終端或驅動陣列。兩種都要有發信器才包含其他地圖的陣列。
    /// </summary>
    public static class RETrade
    {
        public static List<Thing> DigitalForTrade(Map map)
        {
            var result = new List<Thing>();
            if (map == null || WarehubNetworkManager.Instance == null)
                return result;
            foreach (Building_WarehubController controller in Building_OrbitalTradeBeacon.AllPowered(map).SelectMany(WarehubTrade.ControllersInRange).Distinct())
            {
                bool acrossMaps = RimWarehubAPI.CanTradeAcrossMaps(controller);
                foreach (CompREStorageUnit unit in REDigital.UnitsOf(controller.NetworkId))
                {
                    if (acrossMaps || unit.Array?.Map == map)
                        result.AddRange(unit.Contents.InnerListForReading);
                }
            }
            return result;
        }

        public static List<Thing> DigitalForVisitor(Pawn trader)
        {
            var result = new List<Thing>();
            if (trader?.Map == null || WarehubNetworkManager.Instance == null)
                return result;
            foreach (Building_REController controller in WarehubNetworkManager.Instance.Controllers.OfType<Building_REController>().Where(c => c.Spawned && c.IsOnline))
            {
                int network = controller.NetworkId;
                IEnumerable<Thing> doors = Building_WarehubTerminal.SpawnedOn(trader.Map).OfType<Building_RETerminal>().Where(t => t.NetworkId == network && t.HaulDestinationEnabled).Cast<Thing>()
                    .Concat(REDigital.UnitsOf(network).Select(u => u.Array).Where(a => a != null && a.Map == trader.Map).Distinct());
                // 和原版 Pawn_TraderTracker.ReachableForTrade 相同的走法
                if (!doors.Any(d => trader.Map.reachability.CanReach(trader.Position, d, PathEndMode.Touch, TraverseMode.PassDoors, Danger.Some)))
                    continue;
                bool acrossMaps = RimWarehubAPI.CanTradeAcrossMaps(controller);
                foreach (CompREStorageUnit unit in REDigital.UnitsOf(network))
                {
                    if (acrossMaps || unit.Array?.Map == trader.Map)
                        result.AddRange(unit.Contents.InnerListForReading);
                }
            }
            return result;
        }

        /// <summary>原版從信標範圍內拿得到的數量。</summary>
        internal static int AtBeacons(ThingDef def, Map map)
        {
            var seen = new HashSet<Thing>();
            foreach (Building_OrbitalTradeBeacon beacon in Building_OrbitalTradeBeacon.AllPowered(map))
            {
                foreach (IntVec3 cell in beacon.TradeableCells)
                    seen.UnionWith(cell.GetThingList(map).Where(t => t.def == def));
            }
            return seen.Sum(t => t.stackCount);
        }
    }

    [HarmonyPatch(typeof(TradeUtility), nameof(TradeUtility.AllLaunchableThingsForTrade))]
    internal static class Patch_RETrade_AllLaunchableThingsForTrade
    {
        [HarmonyPriority(Priority.Low)]
        private static IEnumerable<Thing> Postfix(IEnumerable<Thing> __result, Map map, ITrader trader)
        {
            foreach (Thing thing in __result)
                yield return thing;
            foreach (Thing thing in RETrade.DigitalForTrade(map))
            {
                if (TradeUtility.PlayerSellableNow(thing, trader))
                    yield return thing;
            }
        }
    }

    [HarmonyPatch(typeof(Pawn_TraderTracker), nameof(Pawn_TraderTracker.ColonyThingsWillingToBuy))]
    internal static class Patch_RETrade_ColonyThingsWillingToBuy
    {
        private static IEnumerable<Thing> Postfix(IEnumerable<Thing> __result, Pawn ___pawn)
        {
            foreach (Thing thing in __result)
                yield return thing;
            foreach (Thing thing in RETrade.DigitalForVisitor(___pawn))
            {
                if (TradeUtility.PlayerSellableNow(thing, ___pawn))
                    yield return thing;
            }
        }
    }

    /// <summary>原版的交易視窗不列沒有放在地圖上的物品。數位物品改看它所在的驅動陣列。</summary>
    [HarmonyPatch(typeof(TradeDeal), "InSellablePosition")]
    internal static class Patch_RETrade_InSellablePosition
    {
        private static void Prefix(ref Thing t)
        {
            if (CompREStorageUnit.Of(t)?.Array is Building_REDriveArray array && array.Spawned)
                t = array;
        }
    }

    [HarmonyPatch]
    internal static class Patch_RETrade_GiveSoldThingToTrader
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(TradeShip), nameof(TradeShip.GiveSoldThingToTrader));
            yield return AccessTools.Method(typeof(Pawn_TraderTracker), nameof(Pawn_TraderTracker.GiveSoldThingToTrader));
        }

        private static void Prefix(ref Thing toGive, int countToGive)
        {
            CompREStorageUnit unit = CompREStorageUnit.Of(toGive);
            if (unit != null)
                toGive = unit.TakeOut(toGive, countToGive) ?? toGive;
        }
    }

    /// <summary>付款：信標範圍內和本體網路都不夠的部分從數位付。</summary>
    [HarmonyPatch(typeof(TradeUtility), nameof(TradeUtility.LaunchThingsOfType))]
    internal static class Patch_RETrade_LaunchThingsOfType
    {
        [HarmonyPriority(Priority.Low)]
        private static void Prefix(ThingDef resDef, ref int debt, Map map, TradeShip trader)
        {
            if (debt <= 0 || map == null)
                return;
            int shortfall = debt - RETrade.AtBeacons(resDef, map);
            if (shortfall <= 0)
                return;
            foreach (Thing held in RETrade.DigitalForTrade(map).Where(t => t.def == resDef).ToList())
            {
                int count = Mathf.Min(shortfall, held.stackCount);
                if (trader != null)
                    trader.GiveSoldThingToTrader(held, count, TradeSession.playerNegotiator);
                else
                    CompREStorageUnit.Of(held).TakeOut(held, count).Destroy();
                shortfall -= count;
                debt -= count;
                if (shortfall <= 0)
                    break;
            }
        }
    }
}
