using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    public class CompProperties_REStorageUnit : CompProperties
    {
        /// <summary>欄位數，一疊佔一欄。</summary>
        public int fields = 8;
        public float powerDraw = 15f;
        /// <summary>插在驅動陣列裡時的圖。</summary>
        public string slotTexPath;

        public CompProperties_REStorageUnit()
        {
            compClass = typeof(CompREStorageUnit);
        }

        public override IEnumerable<StatDrawEntry> SpecialDisplayStats(StatRequest req)
        {
            foreach (StatDrawEntry entry in base.SpecialDisplayStats(req))
                yield return entry;
            yield return new StatDrawEntry(StatCategoryDefOf.Basics, "RWARE_StatFields".Translate(), fields.ToString(), "RWARE_StatFieldsDesc".Translate(CompREStorageUnit.MaxKinds), 5001);
            yield return new StatDrawEntry(StatCategoryDefOf.Basics, "RWARE_StatPowerDraw".Translate(), powerDraw.ToString("F0") + " W", "RWARE_StatPowerDrawDesc".Translate(), 5000);
        }
    }

    /// <summary>
    /// 儲存單元：物品存在這個元件的容器裡，不在地圖上，時間也停止。
    /// 容量 = 欄位數（一疊一欄），種類最多 63。分區（過濾與優先度）跟著單元走。
    /// </summary>
    public class CompREStorageUnit : ThingComp, IThingHolder, IStoreSettingsParent
    {
        public const int MaxKinds = 63;

        private ThingOwner<Thing> contents;
        private StorageSettings partition;
        /// <summary>插在驅動陣列的第幾欄。</summary>
        internal int slot;

        public CompProperties_REStorageUnit Props => (CompProperties_REStorageUnit)props;

        public ThingOwner<Thing> Contents
        {
            get
            {
                if (contents == null)
                    contents = new ThingOwner<Thing>(this, false);
                // 凍結：容器裡的物品不計時（不腐爛、不衰變）。原版沒有存這個旗標，每次都設定
                contents.dontTickContents = true;
                return contents;
            }
        }

        public int Fields => Props.fields;

        public int UsedFields => Contents.Count;

        public bool Empty => Contents.Count == 0;

        public int KindCount
        {
            get
            {
                var kinds = new HashSet<WarehubEntryKey>();
                List<Thing> list = Contents.InnerListForReading;
                for (int i = 0; i < list.Count; i++)
                    kinds.Add(WarehubEntryKey.Of(list[i]));
                return kinds.Count;
            }
        }

        public Building_REDriveArray Array => parent.ParentHolder as Building_REDriveArray;

        // ───────── 分區 ─────────

        public StorageSettings Partition
        {
            get
            {
                if (partition == null)
                    partition = DefaultPartition(this);
                return partition;
            }
        }

        private static StorageSettings DefaultPartition(IStoreSettingsParent owner)
        {
            var settings = new StorageSettings(owner);
            settings.SetFromPreset(StorageSettingsPreset.DefaultStockpile);
            foreach (ThingDef unit in REDigital.UnitDefs)
                settings.filter.SetAllow(unit, false);
            settings.Priority = StoragePriority.Preferred;
            return settings;
        }

        public bool StorageTabVisible => true;

        public StorageSettings GetStoreSettings() => Partition;

        public StorageSettings GetParentStoreSettings() => REDigital.FixedPartition;

        public void Notify_SettingsChanged() => REDigital.Notify_ContentsChanged();

        // ───────── 內容 ─────────

        public bool Allows(Thing thing) => REDigital.CanDigitize(thing) && Partition.AllowedToAccept(thing);

        /// <summary>還能放進多少個（不看分區）。</summary>
        public int RoomFor(Thing thing)
        {
            int limit = thing.def.stackLimit;
            int room = 0;
            bool kindKnown = false;
            WarehubEntryKey key = WarehubEntryKey.Of(thing);
            List<Thing> list = Contents.InnerListForReading;
            for (int i = 0; i < list.Count; i++)
            {
                Thing held = list[i];
                if (held.def != thing.def)
                    continue;
                kindKnown |= key.Matches(held);
                if (held.stackCount < limit && held.CanStackWith(thing))
                    room += limit - held.stackCount;
            }
            int free = Fields - UsedFields;
            if (free > 0 && (kindKnown || KindCount < MaxKinds))
                room += free * limit;
            return room;
        }

        /// <summary>補進還沒滿的同種堆疊，回傳數量。</summary>
        internal int AddToPartial(Thing thing)
        {
            int moved = 0;
            List<Thing> list = Contents.InnerListForReading;
            for (int i = 0; i < list.Count; i++)
            {
                Thing held = list[i];
                if (held.def != thing.def || held.stackCount >= held.def.stackLimit || !held.CanStackWith(thing))
                    continue;
                int before = held.stackCount;
                bool absorbed = held.TryAbsorbStack(thing, true);
                moved += held.stackCount - before;
                if (absorbed)
                    break;
            }
            if (moved > 0)
                REDigital.Notify_ContentsChanged();
            return moved;
        }

        /// <summary>放進空欄位，回傳數量。整疊都放進去時，物品本身就在單元裡。</summary>
        internal int AddToEmpty(Thing thing)
        {
            int moved = 0;
            int left = thing.stackCount;
            while (left > 0 && UsedFields < Fields)
            {
                WarehubEntryKey key = WarehubEntryKey.Of(thing);
                if (!Contents.InnerListForReading.Any(h => key.Matches(h)) && KindCount >= MaxKinds)
                    break;
                int count = Mathf.Min(left, thing.def.stackLimit);
                Thing piece = thing.SplitOff(count);
                if (piece.TryGetComp<CompForbiddable>() is CompForbiddable forbiddable)
                    forbiddable.Forbidden = false;
                if (!Contents.TryAdd(piece, false))
                {
                    Log.Error(RimEnergyMod.LogPrefix + "Could not add " + piece + " to " + parent + ".");
                    break;
                }
                moved += count;
                left -= count;
            }
            if (moved > 0)
                REDigital.Notify_ContentsChanged();
            return moved;
        }

        /// <summary>從單元拿出一部分，拿出來的物品不屬於任何容器。</summary>
        public Thing TakeOut(Thing held, int count)
        {
            if (held == null || count <= 0 || !Contents.Contains(held))
                return null;
            Thing piece = held.SplitOff(Mathf.Min(count, held.stackCount));
            REDigital.Notify_ContentsChanged();
            return piece;
        }

        /// <summary>物品所在的儲存單元，不在單元裡時是 null。</summary>
        public static CompREStorageUnit Of(Thing thing) => thing?.holdingOwner?.Owner as CompREStorageUnit;

        // ───────── 容器 ─────────

        public ThingOwner GetDirectlyHeldThings() => Contents;

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, Contents);
        }

        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            base.PostDestroy(mode, previousMap);
            if (contents != null && contents.Count > 0)
                contents.ClearAndDestroyContents();
            REDigital.Notify_ContentsChanged();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Deep.Look(ref contents, "rwareContents", this);
            Scribe_Deep.Look(ref partition, "rwarePartition", this);
            Scribe_Values.Look(ref slot, "rwareSlot");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                REDigital.Notify_ContentsChanged();
        }

        // ───────── 顯示 ─────────

        public override string TransformLabel(string label) => label + " (" + UsedFields + "/" + Fields + ")";

        public override string CompInspectStringExtra()
        {
            return "RWARE_UnitUsage".Translate(UsedFields, Fields, KindCount, MaxKinds) + "\n"
                + "RWARE_PartitionPriority".Translate(Partition.Priority.Label().CapitalizeFirst());
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra())
                yield return gizmo;
            if (!parent.Spawned)
                yield break;
            foreach (Gizmo gizmo in StorageSettingsClipboard.CopyPasteGizmosFor(Partition))
                yield return gizmo;
        }

        /// <summary>名稱提示：名稱、用量、分區優先度。</summary>
        public string Tooltip => parent.LabelCap + "\n\n" + CompInspectStringExtra();
    }

    /// <summary>選取儲存單元時的「分區」分頁。</summary>
    public class ITab_REPartition : ITab_Storage
    {
        public ITab_REPartition()
        {
            labelKey = "RWARE_TabPartition";
        }
    }
}
