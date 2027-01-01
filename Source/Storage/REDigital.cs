using System;
using System.Collections.Generic;
using System.Linq;
using RimWarehub.API;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>
    /// RE 網路的內容：本體櫃子、驅動陣列裡的儲存單元、儲存匯流排接的容器。
    /// 存入與取出的順序都在這裡決定，終端、匯流排、供應中樞共用。
    /// </summary>
    public static class REDigital
    {
        private static readonly Dictionary<int, List<CompREStorageUnit>> unitsByNetwork = new Dictionary<int, List<CompREStorageUnit>>();
        private static readonly Dictionary<(int network, int thing), bool> depositAnswers = new Dictionary<(int, int), bool>();
        private static int unitsCircuitVersion = -1;
        private static int answersTick = -1;
        private static List<ThingDef> unitDefs;
        private static StorageSettings fixedPartition;

        /// <summary>儲存單元的內容、位置或分區每改變一次加一。</summary>
        public static int Version { get; private set; }

        internal static void Reset()
        {
            unitsByNetwork.Clear();
            depositAnswers.Clear();
            unitsCircuitVersion = -1;
            answersTick = -1;
            Version++;
        }

        public static void Notify_ContentsChanged()
        {
            Version++;
            unitsByNetwork.Clear();
            depositAnswers.Clear();
        }

        // ───────── 單元 ─────────

        public static IReadOnlyList<ThingDef> UnitDefs
            => unitDefs ??= DefDatabase<ThingDef>.AllDefs.Where(d => d.HasComp(typeof(CompREStorageUnit))).ToList();

        /// <summary>分區可以選的物品：能放進儲存區的都可以，除了儲存單元。</summary>
        public static StorageSettings FixedPartition
        {
            get
            {
                if (fixedPartition == null)
                {
                    fixedPartition = new StorageSettings(null);
                    fixedPartition.filter.CopyAllowancesFrom(StorageSettings.EverStorableFixedSettings().filter);
                    foreach (ThingDef def in UnitDefs)
                        fixedPartition.filter.SetAllow(def, false);
                }
                return fixedPartition;
            }
        }

        public static bool CanDigitize(Thing thing)
        {
            return thing != null && !thing.Destroyed && thing.def.category == ThingCategory.Item && thing.def.EverStorable(false)
                && thing.TryGetComp<CompREStorageUnit>() == null;
        }

        /// <summary>運作中的網路裡的儲存單元，依陣列與欄位順序。</summary>
        public static IReadOnlyList<CompREStorageUnit> UnitsOf(int networkId)
        {
            RENetworks.EnsureFresh();
            if (networkId <= 0 || !(WarehubNetworkManager.Instance?.IsOnline(networkId) ?? false))
                return Array.Empty<CompREStorageUnit>();
            if (unitsCircuitVersion != RENetworks.Version)
            {
                unitsByNetwork.Clear();
                unitsCircuitVersion = RENetworks.Version;
            }
            if (!unitsByNetwork.TryGetValue(networkId, out List<CompREStorageUnit> units))
            {
                units = RENetworks.DevicesOf<Building_REDriveArray>(networkId).OrderBy(a => a.thingIDNumber).SelectMany(a => a.Units).ToList();
                unitsByNetwork.Add(networkId, units);
            }
            return units;
        }

        /// <summary>網路裡的數位物品。</summary>
        public static IEnumerable<Thing> DigitalThings(int networkId) => UnitsOf(networkId).SelectMany(u => u.Contents.InnerListForReading);

        /// <summary>整個網路的物品：本體櫃子、數位、儲存匯流排接的容器。</summary>
        public static IEnumerable<Thing> AllThings(int networkId)
        {
            if (!(WarehubNetworkManager.Instance?.IsOnline(networkId) ?? false))
                return Enumerable.Empty<Thing>();
            return WarehubNetworkManager.Instance.ThingsOf(networkId).Concat(DigitalThings(networkId))
                .Concat(REContainer.Of(networkId).SelectMany(c => c.Things));
        }

        public static (int used, int total) FieldUsage(int networkId)
        {
            int used = 0;
            int total = 0;
            foreach (CompREStorageUnit unit in UnitsOf(networkId))
            {
                used += unit.UsedFields;
                total += unit.Fields;
            }
            return (used, total);
        }

        /// <summary>物品在這個網路的儲存匯流排接的容器裡。</summary>
        public static bool InNetworkContainer(int networkId, Thing thing) => REContainer.Of(networkId).Any(c => c.Contains(thing));

        // ───────── 存入 ─────────

        /// <summary>至少能放一部分嗎。搬運掃描會大量詢問，同一個 tick 內記住答案。</summary>
        public static bool CanDeposit(int networkId, Thing thing, Map map, IntVec3 pos)
        {
            if (thing == null || !(WarehubNetworkManager.Instance?.IsOnline(networkId) ?? false))
                return false;
            IReadOnlyList<CompREStorageUnit> units = UnitsOf(networkId);
            int now = Find.TickManager.TicksGame;
            if (answersTick != now)
            {
                depositAnswers.Clear();
                answersTick = now;
            }
            var key = (networkId, thing.thingIDNumber);
            if (!depositAnswers.TryGetValue(key, out bool digital))
            {
                digital = false;
                for (int i = 0; i < units.Count && !digital; i++)
                    digital = units[i].Allows(thing) && units[i].RoomFor(thing) > 0;
                depositAnswers.Add(key, digital);
            }
            return digital || WarehubDeposit.CanDeposit(networkId, thing, map, pos) || REContainer.Of(networkId).Any(c => c.Accepts(thing) && c.RoomFor(thing) > 0);
        }

        /// <summary>
        /// 存入網路，回傳存進去的數量，放不下的留在原處。優先度高的先；同優先度依序是
        /// 單元未滿堆疊、本體櫃子未滿堆疊、單元空欄位、本體櫃子空格、儲存匯流排接的容器。
        /// </summary>
        public static int Deposit(int networkId, Thing thing, Map map, IntVec3 pos)
        {
            if (thing == null || thing.Destroyed || thing.stackCount <= 0 || !(WarehubNetworkManager.Instance?.IsOnline(networkId) ?? false))
                return 0;
            int initial = thing.stackCount;
            int left = initial;
            List<CompREStorageUnit> units = UnitsOf(networkId).Where(u => u.Allows(thing))
                .OrderBy(u => u.Array.Map == map ? 0 : 1)
                .ThenBy(u => u.Array.Map == map && pos.IsValid ? u.Array.Position.DistanceToSquared(pos) : 0)
                .ThenBy(u => u.Array.thingIDNumber).ThenBy(u => u.slot).ToList();
            List<Building_WarehubStorage> cabinets = thing.def.category == ThingCategory.Item
                ? WarehubDeposit.OrderedStorages(networkId, thing, map, pos)
                : new List<Building_WarehubStorage>();
            List<REContainer> containers = REContainer.Of(networkId).Where(c => c.Accepts(thing))
                .OrderBy(c => c.Building.Map == map ? 0 : 1)
                .ThenBy(c => c.Building.Map == map && pos.IsValid ? c.Building.Position.DistanceToSquared(pos) : 0).ToList();
            List<StoragePriority> priorities = units.Select(u => u.Partition.Priority)
                .Concat(cabinets.Select(c => c.GetStoreSettings().Priority))
                .Concat(containers.Select(c => c.Priority))
                .Distinct().OrderByDescending(p => (int)p).ToList();
            bool physical = false;

            foreach (StoragePriority priority in priorities)
            {
                foreach (CompREStorageUnit unit in units.Where(u => u.Partition.Priority == priority))
                {
                    left -= unit.AddToPartial(thing);
                    if (left <= 0)
                        return Done();
                }
                foreach (Building_WarehubStorage cabinet in cabinets.Where(c => c.GetStoreSettings().Priority == priority))
                {
                    int moved = REPlace.MergeInto(cabinet.StoredThings, thing);
                    physical |= moved > 0;
                    left -= moved;
                    if (left <= 0)
                        return Done();
                }
                foreach (CompREStorageUnit unit in units.Where(u => u.Partition.Priority == priority))
                {
                    left -= unit.AddToEmpty(thing);
                    if (left <= 0)
                        return Done();
                }
                foreach (Building_WarehubStorage cabinet in cabinets.Where(c => c.GetStoreSettings().Priority == priority))
                {
                    int moved = REPlace.PlaceInCells(cabinet.AllSlotCellsList(), cabinet.Map, thing);
                    physical |= moved > 0;
                    left -= moved;
                    if (left <= 0)
                        return Done();
                }
                foreach (REContainer container in containers.Where(c => c.Priority == priority))
                {
                    left -= container.Add(thing);
                    if (left <= 0)
                        return Done();
                }
            }
            return Done();

            int Done()
            {
                depositAnswers.Clear();
                if (physical)
                    RimWarehubAPI.Notify_CapacityChanged(null);
                return initial - left;
            }
        }

        // ───────── 取出 ─────────

        /// <summary>玩家從終端取出：本體櫃子 → 數位 → 儲存匯流排接的容器，放在終端旁。</summary>
        public static int Extract(int networkId, WarehubEntryKey key, int count, Map map, IntVec3 cell, bool forbid, List<Thing> placed = null)
        {
            if (count <= 0 || !(WarehubNetworkManager.Instance?.IsOnline(networkId) ?? false))
                return 0;
            int taken = WarehubNetworkUtility.Extract(networkId, key, count, map, cell, forbid, placed);
            foreach (Thing held in DigitalThings(networkId).Where(key.Matches).OrderBy(t => t.stackCount).ToList())
            {
                if (taken >= count)
                    return taken;
                int wanted = Mathf.Min(count - taken, held.stackCount);
                Thing piece = CompREStorageUnit.Of(held)?.TakeOut(held, wanted);
                if (piece == null)
                    continue;
                REPlace.Near(piece, cell, map, forbid, placed);
                taken += wanted;
            }
            foreach (REContainer container in REContainer.Of(networkId).ToList())
            {
                foreach (Thing held in container.Things.Where(key.Matches).ToList())
                {
                    if (taken >= count)
                        return taken;
                    int wanted = Mathf.Min(count - taken, held.stackCount);
                    REPlace.Near(held.SplitOff(wanted), cell, map, forbid, placed);
                    taken += wanted;
                }
            }
            return taken;
        }
    }

    /// <summary>把物品放到地圖上的共用做法。</summary>
    public static class REPlace
    {
        /// <summary>放在附近，不放進本體櫃子。</summary>
        public static void Near(Thing thing, IntVec3 cell, Map map, bool forbid, List<Thing> placed)
        {
            var results = new List<Thing>();
            bool done = GenPlace.TryPlaceThing(thing, cell, map, ThingPlaceMode.Near, (Thing t, int _) => results.Add(t),
                c => WarehubUtility.WarehubAt(c, map) == null);
            if (!done && !thing.Destroyed && !thing.Spawned)
                GenPlace.TryPlaceThing(thing, cell, map, ThingPlaceMode.Near, (Thing t, int _) => results.Add(t));
            foreach (Thing t in results.Distinct())
            {
                if (t.Destroyed)
                    continue;
                t.SetForbidden(forbid, false);
                placed?.Add(t);
            }
        }

        /// <summary>併入同種未滿的堆疊，回傳數量。</summary>
        internal static int MergeInto(IEnumerable<Thing> stacks, Thing thing)
        {
            int moved = 0;
            foreach (Thing held in stacks.Where(h => h != thing && h.def == thing.def && h.stackCount < h.def.stackLimit).ToList())
            {
                if (!held.CanStackWith(thing))
                    continue;
                int before = held.stackCount;
                bool absorbed = held.TryAbsorbStack(thing, true);
                moved += held.stackCount - before;
                if (absorbed)
                    break;
            }
            return moved;
        }

        /// <summary>放進儲存格的空位，回傳數量。放不下的回到原本的地方。</summary>
        internal static int PlaceInCells(List<IntVec3> cells, Map map, Thing thing)
        {
            int moved = 0;
            int left = thing.stackCount;
            foreach (IntVec3 cell in cells.ToList())
            {
                while (left > 0 && StoreUtility.IsGoodStoreCell(cell, map, thing, null, null))
                {
                    int here = PlaceInCell(cell, map, thing, left);
                    if (here <= 0)
                        break;
                    moved += here;
                    left -= here;
                }
                if (left <= 0)
                    break;
            }
            return moved;
        }

        private static int PlaceInCell(IntVec3 cell, Map map, Thing thing, int left)
        {
            int count = Mathf.Min(left, thing.def.stackLimit);
            bool whole = count >= left;
            Map oldMap = whole && thing.Spawned ? thing.Map : null;
            IntVec3 oldPos = thing.PositionHeld;
            ThingOwner oldOwner = whole && !thing.Spawned ? thing.holdingOwner : null;
            Thing piece = thing.SplitOff(count);
            if (GenPlace.TryPlaceThing(piece, cell, map, ThingPlaceMode.Direct, (Thing t, int _) => t.SetForbidden(false, false)))
                return count;
            if (piece.Destroyed)
                return count;
            int placed = count - piece.stackCount;
            if (!whole)
                thing.TryAbsorbStack(piece, false);
            else if (oldOwner != null)
                oldOwner.TryAdd(piece, false);
            else if (oldMap != null)
                GenSpawn.Spawn(piece, oldPos, oldMap);
            return placed;
        }
    }
}
