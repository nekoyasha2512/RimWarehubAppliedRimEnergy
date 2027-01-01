using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWarehub.API;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>牆掛匯流排的共同部分。作用格是面板所在的那一格（牆前面那格）。</summary>
    public abstract class Building_REBus : Building, IStoreSettingsParent
    {
        public const int Interval = 60;

        private StorageSettings filter;
        private CompRENode node;

        public CompRENode Node => node ??= GetComp<CompRENode>();

        public int NetworkId => Node.NetworkId;

        public bool Working => Spawned && Node.Online;

        /// <summary>有沒有過濾設定（儲存匯流排沒有）。</summary>
        public virtual bool HasFilter => true;

        public bool StorageTabVisible => HasFilter;

        public StorageSettings Filter => filter ??= NewFilter();

        public StorageSettings GetStoreSettings() => Filter;

        public StorageSettings GetParentStoreSettings() => REDigital.FixedPartition;

        public void Notify_SettingsChanged()
        {
        }

        protected virtual void SetDefaultFilter(ThingFilter target) => target.SetDisallowAll();

        private StorageSettings NewFilter()
        {
            var settings = new StorageSettings(this);
            SetDefaultFilter(settings.filter);
            return settings;
        }

        /// <summary>每 60 tick 做一次。</summary>
        protected abstract void DoWork();

        /// <summary>測試用：立刻做一次。</summary>
        internal void WorkNow()
        {
            if (Working)
                DoWork();
        }

        protected override void Tick()
        {
            base.Tick();
            if (this.IsHashIntervalTick(Interval) && Working)
                DoWork();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            if (HasFilter)
                Scribe_Deep.Look(ref filter, "rwareFilter", this);
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
                yield return gizmo;
            if (!HasFilter || !Spawned || Faction != Faction.OfPlayer)
                yield break;
            foreach (Gizmo gizmo in StorageSettingsClipboard.CopyPasteGizmosFor(Filter))
                yield return gizmo;
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder(base.GetInspectString());
            if (!Spawned)
                return sb.ToString();
            sb.AppendInNewLine(Node.InspectLine());
            string extra = ExtraInspectLine();
            if (!extra.NullOrEmpty())
                sb.AppendInNewLine(extra);
            return sb.ToString();
        }

        protected virtual string ExtraInspectLine() => null;
    }

    /// <summary>匯流排的「過濾」分頁，沒有優先度。</summary>
    public class ITab_REBusFilter : ITab_Storage
    {
        public ITab_REBusFilter()
        {
            labelKey = "RWARE_TabFilter";
        }

        protected override bool IsPrioritySettingVisible => false;
    }

    /// <summary>輸入匯流排：把作用格上的東西送進網路，每 60 tick 一疊。</summary>
    public class Building_REInputBus : Building_REBus
    {
        private bool networkFull;

        public bool NetworkFull => networkFull;

        protected override void SetDefaultFilter(ThingFilter target)
        {
            target.CopyAllowancesFrom(REDigital.FixedPartition.filter);
            target.SetAllow(ThingCategoryDefOf.Chunks, false);
        }

        /// <summary>可以抽的東西：不禁止、沒人正要搬、不在本體櫃子或儲存匯流排接的容器裡、不是儲存單元。</summary>
        private bool CanPull(Thing thing)
        {
            return thing.def.category == ThingCategory.Item && !thing.IsForbidden(Faction.OfPlayer) && Filter.AllowedToAccept(thing)
                && thing.TryGetComp<CompREStorageUnit>() == null
                && !Map.reservationManager.IsReservedByAnyoneOf(thing, Faction.OfPlayer)
                && !Map.physicalInteractionReservationManager.IsReserved(thing);
        }

        protected override void DoWork()
        {
            networkFull = false;
            if (WarehubUtility.WarehubAt(Position, Map) != null)
                return;
            foreach (Thing thing in Position.GetThingList(Map).Where(CanPull).ToList())
            {
                if (REDigital.InNetworkContainer(NetworkId, thing))
                    continue;
                if (REDigital.Deposit(NetworkId, thing, Map, Position) > 0)
                {
                    networkFull = false;
                    return;
                }
                networkFull = true;
            }
        }

        protected override string ExtraInspectLine() => Working && networkFull ? (string)"RWARE_NetworkFull".Translate() : null;
    }

    /// <summary>輸出匯流排：勾選的物品在作用格上各保持 N 個，每 60 tick 補一疊。</summary>
    public class Building_REOutputBus : Building_REBus
    {
        private int keepCount;

        public int KeepCount
        {
            get => keepCount;
            set => keepCount = Mathf.Max(0, value);
        }

        /// <summary>這一格是不是同網路某座輸出匯流排的作用格。</summary>
        public static bool OnOutputCell(int networkId, IntVec3 cell, Map map)
        {
            if (networkId <= 0 || map == null || !cell.InBounds(map))
                return false;
            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is Building_REOutputBus bus && bus.NetworkId == networkId)
                    return true;
            }
            return false;
        }

        private struct Source
        {
            public Thing thing;
            public int priority;
            public int available;
        }

        protected override void DoWork()
        {
            if (keepCount <= 0 || WarehubUtility.WarehubAt(Position, Map) != null)
                return;
            var here = new Dictionary<ThingDef, int>();
            foreach (Thing thing in Position.GetThingList(Map))
            {
                if (thing.def.category == ThingCategory.Item)
                    here[thing.def] = here.TryGetValue(thing.def, out int n) ? n + thing.stackCount : thing.stackCount;
            }
            var done = new HashSet<ThingDef>();
            heldBack.Clear();
            foreach (Source source in Sources().OrderBy(s => s.priority).ThenBy(s => s.thing.stackCount))
            {
                ThingDef def = source.thing.def;
                here.TryGetValue(def, out int count);
                if (count >= keepCount || done.Contains(def))
                    continue;
                if (PulledBack(source.thing))
                {
                    heldBack.Add(def);
                    done.Add(def);
                    continue;
                }
                if (!TargetAccepts(source.thing) || !StoreUtility.IsGoodStoreCell(Position, Map, source.thing, null, null))
                    continue;
                int wanted = Mathf.Min(keepCount - count, source.available, def.stackLimit);
                if (wanted > 0 && Output(source.thing, wanted))
                    return;
                done.Add(def);
            }
        }

        private IEnumerable<Source> Sources()
        {
            int id = NetworkId;
            foreach (Building_WarehubStorage cabinet in WarehubNetworkManager.Instance.StoragesOf(id))
            {
                foreach (Thing thing in cabinet.StoredThings)
                {
                    if (Filter.AllowedToAccept(thing) && !thing.Map.reservationManager.IsReservedByAnyoneOf(thing, Faction.OfPlayer))
                        yield return new Source { thing = thing, priority = (int)cabinet.GetStoreSettings().Priority, available = thing.stackCount };
                }
            }
            foreach (CompREStorageUnit unit in REDigital.UnitsOf(id))
            {
                foreach (Thing thing in unit.Contents.InnerListForReading)
                {
                    if (!Filter.AllowedToAccept(thing))
                        continue;
                    int available = REFetch.Unreserved(thing);
                    if (available > 0)
                        yield return new Source { thing = thing, priority = (int)unit.Partition.Priority, available = available };
                }
            }
            foreach (REContainer container in REContainer.Of(id))
            {
                // 作用格上的容器就是目的地，不能自己拿自己的
                if (container.Building.Map == Map && container.Building.OccupiedRect().Contains(Position))
                    continue;
                foreach (Thing thing in container.Things)
                {
                    if (Filter.AllowedToAccept(thing) && (!thing.Spawned || !thing.Map.reservationManager.IsReservedByAnyoneOf(thing, Faction.OfPlayer)))
                        yield return new Source { thing = thing, priority = (int)container.Priority, available = thing.stackCount };
                }
            }
        }

        /// <summary>上次動作時因為會被搬回去而沒有輸出的物品，資訊欄說明用。</summary>
        private readonly HashSet<ThingDef> heldBack = new HashSet<ThingDef>();

        /// <summary>
        /// 同地圖、同網路有優先度更高又收這種物品的倉儲櫃：小人會把輸出的東西搬回櫃子，再被輸出，沒完沒了。
        /// 作用格不是儲存區時另有提醒，照使用者的意思輸出。
        /// </summary>
        private bool PulledBack(Thing thing)
        {
            SlotGroup group = Position.GetSlotGroup(Map);
            if (group == null)
                return false;
            foreach (Building_WarehubStorage cabinet in WarehubNetworkManager.Instance.StoragesOf(NetworkId))
            {
                if (cabinet.Map == Map && cabinet.GetStoreSettings().Priority > group.Settings.Priority && cabinet.Accepts(thing))
                    return true;
            }
            return false;
        }

        /// <summary>作用格上有架子時照架子的設定，空地都可以。</summary>
        private bool TargetAccepts(Thing thing)
        {
            Building edifice = Position.GetEdifice(Map);
            return !(edifice is Building_Storage storage) || storage.Accepts(thing);
        }

        private bool Output(Thing thing, int count)
        {
            CompREStorageUnit unit = CompREStorageUnit.Of(thing);
            bool cabinet = thing.Spawned && WarehubUtility.WarehubAt(thing.Position, thing.Map) != null;
            Thing piece = unit != null ? unit.TakeOut(thing, count) : thing.SplitOff(Mathf.Min(count, thing.stackCount));
            if (piece == null)
                return false;
            if (cabinet)
                RimWarehubAPI.Notify_CapacityChanged(null);
            if (GenPlace.TryPlaceThing(piece, Position, Map, ThingPlaceMode.Direct, (Thing t, int _) => t.SetForbidden(false, false)))
                return true;
            if (piece.Destroyed || piece.Spawned)
                return true;
            int left = piece.stackCount;
            if (REDigital.Deposit(NetworkId, piece, Map, Position) < left && !piece.Destroyed && !piece.Spawned && piece.holdingOwner == null)
                REPlace.Near(piece, Position, Map, false, null);
            return left < count;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref keepCount, "rwareKeepCount");
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
                yield return gizmo;
            if (!Spawned || Faction != Faction.OfPlayer)
                yield break;
            yield return new Command_Action
            {
                defaultLabel = "RWARE_KeepCount".Translate(keepCount),
                defaultDesc = "RWARE_KeepCountDesc".Translate(),
                icon = def.uiIcon,
                action = () => Find.WindowStack.Add(new Dialog_KeepCount(Find.Selector.SelectedObjects.OfType<Building_REOutputBus>().ToList()))
            };
        }

        protected override string ExtraInspectLine()
        {
            string text = "RWARE_KeepCount".Translate(keepCount);
            // 放在不是儲存區的空地時，小人會把東西搬回網路的其他地方
            if (Position.GetSlotGroup(Map) == null)
                text += "\n" + "RWARE_OutputNotStorage".Translate();
            else if (keepCount > 0 && heldBack.Count > 0)
                text += "\n" + "RWARE_OutputHeldBack".Translate(heldBack.Select(d => d.label).ToCommaList());
            return text;
        }
    }

    public class Dialog_KeepCount : Window
    {
        private readonly List<Building_REOutputBus> buses;
        private int value;
        private string buffer;

        public Dialog_KeepCount(List<Building_REOutputBus> buses)
        {
            this.buses = buses;
            value = buses.Count > 0 ? buses[0].KeepCount : 0;
            doCloseX = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = true;
        }

        public override Vector2 InitialSize => new Vector2(380f, 190f);

        public override void DoWindowContents(Rect inRect)
        {
            Widgets.Label(new Rect(0f, 0f, inRect.width, 50f), "RWARE_KeepCountDesc".Translate());
            Widgets.IntEntry(new Rect(0f, 58f, inRect.width, 28f), ref value, ref buffer);
            value = Mathf.Clamp(value, 0, 99999);
            if (Widgets.ButtonText(new Rect(inRect.width / 2f - 60f, inRect.height - 34f, 120f, 34f), "OK".Translate()))
                OnAcceptKeyPressed();
        }

        public override void OnAcceptKeyPressed()
        {
            foreach (Building_REOutputBus bus in buses)
                bus.KeepCount = value;
            Close();
        }
    }
}
