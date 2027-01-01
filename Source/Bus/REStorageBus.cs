using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>儲存匯流排：把作用格上的容器接進網路。沒有自己的設定，只看容器的儲存設定。</summary>
    public class Building_REStorageBus : Building_REBus
    {
        public override bool HasFilter => false;

        protected override void DoWork()
        {
        }

        /// <summary>作用格上可以接的容器。</summary>
        public Building Target
        {
            get
            {
                if (!Spawned)
                    return null;
                List<Thing> things = Position.GetThingList(Map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is Building building && IsValidTarget(building))
                        return building;
                }
                return null;
            }
        }

        /// <summary>儲存建築或有儲存設定的容器。牆掛物、本體與 RE 裝置、運輸艙、裝人的都不算。</summary>
        public static bool IsValidTarget(Building building)
        {
            if (building == null || !building.Spawned || building.def.building.isAttachment)
                return false;
            if (building is Building_WarehubStorage || building is Building_WarehubTerminal || building.GetComp<CompRENode>() != null)
                return false;
            if (building.GetComp<CompTransporter>() != null || building is Building_Casket || building is Building_Enterable || building is IThingHolderWithDrawnPawn)
                return false;
            if (building is Building_Storage)
                return true;
            return building is IStoreSettingsParent && building is IThingHolder holder && holder.GetDirectlyHeldThings() is ThingOwner contents
                && !contents.Any(t => t is Pawn || t is Corpse);
        }

        protected override string ExtraInspectLine()
        {
            Building target = Target;
            return target == null
                ? "RWARE_StorageBusNoTarget".Translate()
                : "RWARE_StorageBusTarget".Translate(target.LabelCap, new REContainer(target).Things.Sum(t => t.stackCount));
        }
    }

    /// <summary>儲存匯流排接的一座容器。</summary>
    public readonly struct REContainer
    {
        public readonly Building Building;

        public REContainer(Building building)
        {
            Building = building;
        }

        /// <summary>這個網路接的容器。同一座接了好幾個匯流排時只算一次。</summary>
        public static List<REContainer> Of(int networkId)
        {
            var result = new List<REContainer>();
            if (networkId <= 0 || !(WarehubNetworkManager.Instance?.IsOnline(networkId) ?? false))
                return result;
            foreach (Building_REStorageBus bus in RENetworks.DevicesOf<Building_REStorageBus>(networkId))
            {
                Building target = bus.Target;
                if (target == null)
                    continue;
                bool known = false;
                for (int i = 0; i < result.Count; i++)
                    known |= result[i].Building == target;
                if (!known)
                    result.Add(new REContainer(target));
            }
            return result;
        }

        private StorageSettings Settings => (Building as IStoreSettingsParent)?.GetStoreSettings();

        private ThingOwner Owner => Building is Building_Storage ? null : (Building as IThingHolder)?.GetDirectlyHeldThings();

        /// <summary>容器自己的優先度，沒有設定時算普通。</summary>
        public StoragePriority Priority => Settings?.Priority ?? StoragePriority.Normal;

        public IEnumerable<Thing> Things
        {
            get
            {
                if (Building is Building_Storage storage)
                {
                    Map map = storage.Map;
                    return storage.AllSlotCellsList().SelectMany(c => c.GetThingList(map)).Where(t => t.def.category == ThingCategory.Item);
                }
                return Owner ?? Enumerable.Empty<Thing>();
            }
        }

        public bool Contains(Thing thing)
        {
            if (thing == null)
                return false;
            if (Building is Building_Storage)
                return thing.Spawned && thing.Map == Building.Map && Building.OccupiedRect().Contains(thing.Position);
            return thing.holdingOwner != null && thing.holdingOwner == Owner;
        }

        public bool Accepts(Thing thing)
        {
            if (Contains(thing))
                return false;
            return Building is IHaulDestination destination ? destination.Accepts(thing) : Settings?.AllowedToAccept(thing) ?? true;
        }

        /// <summary>放得下多少（儲存建築只回答有沒有空位）。</summary>
        public int RoomFor(Thing thing)
        {
            if (Building is Building_Storage storage)
            {
                foreach (IntVec3 cell in storage.AllSlotCellsList())
                {
                    if (StoreUtility.IsGoodStoreCell(cell, storage.Map, thing, null, null))
                        return 1;
                }
                return 0;
            }
            return Owner?.GetCountCanAccept(thing) ?? 0;
        }

        /// <summary>放進容器，回傳數量。</summary>
        internal int Add(Thing thing)
        {
            if (Building is Building_Storage storage)
            {
                int before = thing.stackCount;
                int moved = REPlace.MergeInto(Things, thing);
                return moved >= before ? moved : moved + REPlace.PlaceInCells(storage.AllSlotCellsList(), storage.Map, thing);
            }
            ThingOwner owner = Owner;
            int count = Mathf.Min(owner?.GetCountCanAccept(thing) ?? 0, thing.stackCount);
            if (count <= 0)
                return 0;
            Thing piece = thing.SplitOff(count);
            if (owner.TryAdd(piece))
                return count;
            if (piece != thing)
            {
                thing.TryAbsorbStack(piece, false);
                return 0;
            }
            Log.Error(RimEnergyMod.LogPrefix + Building + " refused " + piece + " after accepting it.");
            GenPlace.TryPlaceThing(piece, Building.Position, Building.Map, ThingPlaceMode.Near);
            return count;
        }
    }
}
