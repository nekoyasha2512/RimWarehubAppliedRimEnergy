using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>驅動陣列上單元與用量燈的位置，單位是貼圖像素，左上角是原點。</summary>
    public class DriveArrayGraphicsExtension : DefModExtension
    {
        public Vector2 textureSize = new Vector2(256f, 128f);
        public Vector2 unitStart = new Vector2(23f, 58.5f);
        public Vector2 ledStart = new Vector2(23f, 104f);
        public float spacing = 30f;
        public Vector2 unitSize = new Vector2(26f, 77f);
        public Vector2 ledSize = new Vector2(8f, 8f);
        public string ledGreen;
        public string ledYellow;
        public string ledRed;

        /// <summary>第 i 欄的單元（或燈）相對於建築中心的位置，單位是格。</summary>
        public Vector2 OffsetFor(int i, bool led, Rot4 rot)
        {
            Vector2 start = led ? ledStart : unitStart;
            float along = start.x + spacing * i;
            // 東向的貼圖是直的：長邊朝下，原本的上下變成左右
            if (rot.IsHorizontal)
            {
                float x = (start.y - textureSize.y / 2f) / 128f;
                float z = (textureSize.x / 2f - along) / 128f;
                return new Vector2(rot == Rot4.West ? -x : x, z);
            }
            return new Vector2((along - textureSize.x / 2f) / 128f, (textureSize.y / 2f - start.y) / 128f);
        }
    }

    public enum REUnitLight
    {
        Off,
        Green,
        Yellow,
        Red
    }

    /// <summary>RE 驅動陣列：最多插 8 個儲存單元。小人不會自己把單元搬進來，由玩家指定。</summary>
    public class Building_REDriveArray : Building, IThingHolder, IREPowerDraw
    {
        public const int SlotCount = 8;

        private ThingOwner<Thing> units;
        private CompRENode node;
        private int printedLook;

        public Building_REDriveArray()
        {
            units = new ThingOwner<Thing>(this, false);
        }

        public CompRENode Node => node ??= GetComp<CompRENode>();

        /// <summary>插著的單元，依欄位順序。</summary>
        public IEnumerable<CompREStorageUnit> Units
            => units.Select(u => u.TryGetComp<CompREStorageUnit>()).Where(u => u != null).OrderBy(u => u.slot);

        public int UnitCount => units.Count;

        public bool HasFreeSlot => units.Count < SlotCount;

        public CompREStorageUnit UnitAt(int slot)
        {
            for (int i = 0; i < units.Count; i++)
            {
                CompREStorageUnit unit = units[i].TryGetComp<CompREStorageUnit>();
                if (unit != null && unit.slot == slot)
                    return unit;
            }
            return null;
        }

        public float REPowerDraw => Node.Props.powerDraw + Units.Sum(u => u.Props.powerDraw);

        // ───────── 插拔 ─────────

        /// <summary>插入單元到指定欄位（-1 = 第一個空欄位）。</summary>
        public bool TryInsert(Thing unit, int slot = -1)
        {
            CompREStorageUnit comp = unit.TryGetComp<CompREStorageUnit>();
            if (comp == null || !HasFreeSlot || slot >= SlotCount || slot >= 0 && UnitAt(slot) != null)
                return false;
            if (slot < 0)
            {
                slot = 0;
                while (UnitAt(slot) != null)
                    slot++;
            }
            if (!units.TryAddOrTransfer(unit.Spawned ? unit.SplitOff(1) : unit, false))
                return false;
            comp.slot = slot;
            Notify_UnitsChanged();
            return true;
        }

        /// <summary>取出單元放在旁邊，不設為禁止。</summary>
        public bool TryEject(CompREStorageUnit unit)
        {
            if (unit == null || !Spawned || !units.Contains(unit.parent))
                return false;
            bool dropped = units.TryDrop(unit.parent, InteractionCell, Map, ThingPlaceMode.Near, out Thing _, (Thing t, int _) => t.SetForbidden(false, false),
                c => WarehubUtility.WarehubAt(c, Map) == null);
            Notify_UnitsChanged();
            return dropped;
        }

        private void Notify_UnitsChanged()
        {
            REDigital.Notify_ContentsChanged();
            Node.circuit?.Controller?.UpdatePower();
            RefreshLook();
        }

        // ───────── 容器 ─────────

        public ThingOwner GetDirectlyHeldThings() => units;

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, units);
        }

        // ───────── 生命週期 ─────────

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            REDigital.Notify_ContentsChanged();
            printedLook = LookHash();
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            // 單元連同內容與分區掉在原地
            if (Spawned && units.Count > 0)
            {
                Map map = Map;
                units.TryDropAll(Position, map, ThingPlaceMode.Near, (Thing t, int _) => t.SetForbidden(false, false),
                    c => WarehubUtility.WarehubAt(c, map) == null);
            }
            base.Destroy(mode);
            REDigital.Notify_ContentsChanged();
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            base.DeSpawn(mode);
            REDigital.Notify_ContentsChanged();
        }

        protected override void Tick()
        {
            base.Tick();
            if (this.IsHashIntervalTick(60))
                RefreshLook();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref units, "rwareUnits", this);
            // 很早的版本把分區存在陣列上，讀到就轉給裡面的單元
            StorageSettings legacy = null;
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                Scribe_Deep.Look(ref legacy, "settings");
                legacyPartition = legacy;
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                units ??= new ThingOwner<Thing>(this, false);
                MigrateLegacyPartition();
            }
        }

        private StorageSettings legacyPartition;

        private void MigrateLegacyPartition()
        {
            if (legacyPartition?.filter == null)
                return;
            foreach (CompREStorageUnit unit in Units)
                unit.Partition.CopyFrom(legacyPartition);
            legacyPartition = null;
        }

        // ───────── 外觀 ─────────

        /// <summary>用量燈：綠 = 還有空間、黃 = 用了 75% 或種類滿了、紅 = 欄位全滿、離線不亮。</summary>
        public REUnitLight LightFor(CompREStorageUnit unit)
        {
            if (unit == null || !Node.Online)
                return REUnitLight.Off;
            if (unit.UsedFields >= unit.Fields)
                return REUnitLight.Red;
            return unit.UsedFields >= unit.Fields * 0.75f || unit.KindCount >= CompREStorageUnit.MaxKinds ? REUnitLight.Yellow : REUnitLight.Green;
        }

        internal int LookHash()
        {
            int hash = 17;
            for (int i = 0; i < SlotCount; i++)
            {
                CompREStorageUnit unit = UnitAt(i);
                hash = Gen.HashCombineInt(hash, unit == null ? 0 : unit.parent.def.shortHash * 4 + (int)LightFor(unit));
            }
            return hash;
        }

        /// <summary>外觀變了才重畫。</summary>
        internal bool RefreshLook()
        {
            if (!Spawned)
                return false;
            int look = LookHash();
            if (look == printedLook)
                return false;
            printedLook = look;
            DirtyMapMesh(Map);
            return true;
        }

        public override void Print(SectionLayer layer)
        {
            base.Print(layer);
            DriveArrayGraphicsExtension ext = def.GetModExtension<DriveArrayGraphicsExtension>();
            if (ext == null)
                return;
            Vector3 center = this.TrueCenter();
            float angle = Rotation.IsHorizontal ? 90f : 0f;
            for (int i = 0; i < SlotCount; i++)
            {
                CompREStorageUnit unit = UnitAt(i);
                if (unit == null)
                    continue;
                Layer(unit.Props.slotTexPath, ext.OffsetFor(i, false, Rotation), ext.unitSize, angle, 0.02f);
                string led = LightFor(unit) switch
                {
                    REUnitLight.Green => ext.ledGreen,
                    REUnitLight.Yellow => ext.ledYellow,
                    REUnitLight.Red => ext.ledRed,
                    _ => null
                };
                if (led != null)
                    Layer(led, ext.OffsetFor(i, true, Rotation), ext.ledSize, 0f, 0.04f);
            }

            void Layer(string path, Vector2 offset, Vector2 size, float rot, float altitude)
            {
                if (path.NullOrEmpty())
                    return;
                Printer_Plane.PrintPlane(layer, center + new Vector3(offset.x, altitude, offset.y), size / 128f, MaterialPool.MatFrom(path, ShaderDatabase.Transparent), rot);
            }
        }

        // ───────── 介面 ─────────

        public override string GetInspectString()
        {
            var sb = new StringBuilder(base.GetInspectString());
            if (!Spawned)
                return sb.ToString();
            sb.AppendInNewLine("RWARE_ArrayUnits".Translate(units.Count, SlotCount));
            sb.AppendInNewLine("RWARE_DigitalUsage".Translate(Units.Sum(u => u.UsedFields), Units.Sum(u => u.Fields)));
            sb.AppendInNewLine(Node.InspectLine());
            return sb.ToString();
        }
    }
}
