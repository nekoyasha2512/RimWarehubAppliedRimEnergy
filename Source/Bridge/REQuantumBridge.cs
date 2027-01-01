using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using RimWarehub.API;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub.AppliedRimEnergy
{
    // ───────── 同步卡 ─────────

    public class CompProperties_RESyncCard : CompProperties
    {
        public CompProperties_RESyncCard()
        {
            compClass = typeof(CompRESyncCard);
        }
    }

    /// <summary>網路同步卡：一次做兩張，編號相同。兩座量子橋各插一張就連線。</summary>
    public class CompRESyncCard : ThingComp
    {
        internal int linkId;

        public int LinkId => linkId;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            // 不是在工作台做的（開發者模式、其他模組給的）也要有編號
            if (linkId <= 0)
                linkId = GameComponent_RimEnergy.Instance.NewLinkId();
        }

        public override void PostSplitOff(Thing piece)
        {
            base.PostSplitOff(piece);
            CompRESyncCard other = piece.TryGetComp<CompRESyncCard>();
            if (other != null)
                other.linkId = linkId;
        }

        public override bool AllowStackWith(Thing other) => false;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref linkId, "rwareLinkId");
        }

        public override string TransformLabel(string label) => linkId > 0 ? label + " #" + linkId : label;

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra())
                yield return gizmo;
            if (!parent.Spawned)
                yield break;
            yield return new Command_Action
            {
                defaultLabel = "RWARE_DestroyCard".Translate(),
                defaultDesc = "RWARE_DestroyCardDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel"),
                action = () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("RWARE_DestroyCardConfirm".Translate(parent.LabelCap), () =>
                {
                    if (!parent.Destroyed)
                        parent.Destroy();
                }, true))
            };
        }
    }

    /// <summary>配方一次產出兩張：拆成兩張分開的卡，編號相同。</summary>
    [HarmonyPatch(typeof(GenRecipe), nameof(GenRecipe.MakeRecipeProducts))]
    internal static class Patch_GenRecipe_SyncCards
    {
        private static IEnumerable<Thing> Postfix(IEnumerable<Thing> __result)
        {
            foreach (Thing product in __result)
            {
                if (product.TryGetComp<CompRESyncCard>() == null)
                {
                    yield return product;
                    continue;
                }
                foreach (Thing card in SplitCards(product))
                    yield return card;
            }
        }

        internal static List<Thing> SplitCards(Thing cards)
        {
            var result = new List<Thing>();
            cards.TryGetComp<CompRESyncCard>().linkId = GameComponent_RimEnergy.Instance.NewLinkId();
            while (cards.stackCount > 1)
                result.Add(cards.SplitOff(1));
            result.Add(cards);
            return result;
        }
    }

    // ───────── 量子橋 ─────────

    /// <summary>量子橋：RE 連接點，插同編號同步卡的另一座有電時，把兩邊的線纜網路接起來。</summary>
    public class Building_REQuantumBridge : Building, IThingHolder
    {
        private ThingOwner<Thing> slot;
        private CompPowerTrader power;
        private CompRENode node;

        public Building_REQuantumBridge()
        {
            slot = new ThingOwner<Thing>(this, true);
        }

        public CompRENode Node => node ??= GetComp<CompRENode>();

        public bool Powered => Spawned && ((power ??= GetComp<CompPowerTrader>())?.PowerOn ?? false);

        public Thing Card => slot.Count > 0 ? slot[0] : null;

        public int LinkId => Card?.TryGetComp<CompRESyncCard>()?.LinkId ?? 0;

        /// <summary>插著同編號卡的其他量子橋，不管有沒有電。</summary>
        public Building_REQuantumBridge Partner
            => LinkId <= 0 ? null : REBridges.All.Where(b => b != this && b.LinkId == LinkId).OrderByDescending(b => b.Powered).ThenBy(b => b.thingIDNumber).FirstOrDefault();

        public bool TryInsert(Thing card)
        {
            if (Card != null || card.TryGetComp<CompRESyncCard>() == null)
                return false;
            if (!slot.TryAddOrTransfer(card.Spawned ? card.SplitOff(1) : card, false))
                return false;
            RENetworks.SetDirty();
            return true;
        }

        public void EjectCard()
        {
            if (!Spawned || Card == null)
                return;
            Map map = Map;
            slot.TryDropAll(Position, map, ThingPlaceMode.Near, (Thing t, int _) => t.SetForbidden(false, false), c => WarehubUtility.WarehubAt(c, map) == null);
            RENetworks.SetDirty();
        }

        public ThingOwner GetDirectlyHeldThings() => slot;

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, slot);
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            EjectCard();
            base.Destroy(mode);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref slot, "rwareCard", this);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                slot ??= new ThingOwner<Thing>(this, true);
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
                yield return gizmo;
            if (Card == null || Faction != Faction.OfPlayer)
                yield break;
            yield return new Command_Action
            {
                defaultLabel = "RWARE_EjectCard".Translate(),
                defaultDesc = "RWARE_EjectCardDesc".Translate(),
                icon = Card.def.uiIcon,
                action = EjectCard
            };
        }

        /// <summary>所在地圖的座標，格式和世界地圖左下角一樣。</summary>
        public static string CoordsOf(Map map)
        {
            if (map == null || !map.Tile.Valid)
                return "?";
            Vector2 location = Find.WorldGrid.LongLatOf(map.Tile);
            return location.y.ToStringLatitude() + " " + location.x.ToStringLongitude();
        }

        /// <summary>連線狀況那一行。</summary>
        public string LinkLine()
        {
            if (Card == null)
                return "RWARE_BridgeNoCard".Translate();
            Building_REQuantumBridge other = Partner;
            if (other == null)
                return "RWARE_BridgeNoPartner".Translate(LinkId);
            if (!Powered)
                return "RWARE_BridgeNoPower".Translate();
            if (!other.Powered)
                return "RWARE_BridgePartnerNoPower".Translate(CoordsOf(other.Map));
            RENetworks.EnsureFresh();
            return REBridges.Refused(LinkId) ? "RWARE_BridgeTwoControllers".Translate() : "RWARE_BridgeLinked".Translate(CoordsOf(other.Map));
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder(base.GetInspectString());
            if (!Spawned)
                return sb.ToString();
            if (Card != null)
                sb.AppendInNewLine(Card.LabelCap);
            sb.AppendInNewLine(LinkLine());
            sb.AppendInNewLine(Node.InspectLine());
            return sb.ToString();
        }
    }

    /// <summary>把各地圖的線纜網路用量子橋接起來。</summary>
    public static class REBridges
    {
        private static int powerHash;
        private static readonly HashSet<int> refused = new HashSet<int>();

        /// <summary>所有地圖上的量子橋。</summary>
        public static IEnumerable<Building_REQuantumBridge> All
            => RENetworks.Maps.SelectMany(m => m.Nodes).Select(n => n.parent).OfType<Building_REQuantumBridge>().Where(b => b.Spawned);

        /// <summary>這個編號有電，但因為兩邊都有控制器所以沒接。</summary>
        public static bool Refused(int linkId) => refused.Contains(linkId);

        private static int CurrentPowerHash()
        {
            int hash = 17;
            foreach (Building_REQuantumBridge bridge in All)
                hash = Gen.HashCombineInt(hash, bridge.thingIDNumber * 2 + (bridge.Powered ? 1 : 0));
            return hash;
        }

        /// <summary>量子橋的供電改變時重算網路。</summary>
        internal static void CheckPower()
        {
            if (CurrentPowerHash() != powerHash)
                RENetworks.SetDirty();
        }

        /// <summary>聯集合併：合併後會有兩座以上控制器的不接。沒有控制器的線纜網路借用唯一那座控制器。</summary>
        internal static void Resolve(List<RECircuit> circuits)
        {
            refused.Clear();
            powerHash = CurrentPowerHash();
            foreach (RECircuit circuit in circuits)
                circuit.bridgedController = null;
            var parent = new Dictionary<RECircuit, RECircuit>();
            var controllers = new Dictionary<RECircuit, List<Building_REController>>();
            foreach (RECircuit circuit in circuits)
            {
                parent[circuit] = circuit;
                controllers[circuit] = circuit.controllers.ToList();
            }

            RECircuit Root(RECircuit c)
            {
                while (parent[c] != c)
                    c = parent[c];
                return c;
            }

            foreach (IGrouping<int, Building_REQuantumBridge> pair in All.Where(b => b.LinkId > 0 && b.Powered && b.Node.circuit != null)
                .GroupBy(b => b.LinkId).OrderBy(g => g.Key))
            {
                List<RECircuit> ends = pair.OrderBy(b => b.thingIDNumber).Select(b => b.Node.circuit).ToList();
                for (int i = 1; i < ends.Count; i++)
                {
                    RECircuit a = Root(ends[0]);
                    RECircuit b = Root(ends[i]);
                    if (a == b)
                        continue;
                    if (controllers[a].Count + controllers[b].Count > 1)
                    {
                        refused.Add(pair.Key);
                        continue;
                    }
                    parent[b] = a;
                    controllers[a].AddRange(controllers[b]);
                }
            }
            foreach (RECircuit circuit in circuits)
            {
                List<Building_REController> group = controllers[Root(circuit)];
                if (circuit.controllers.Count == 0 && group.Count == 1)
                    circuit.bridgedController = group[0];
            }
        }

        /// <summary>給本體：這座控制器經由量子橋涵蓋的其他地圖。</summary>
        internal static IEnumerable<Map> LentMaps(Building_WarehubController controller)
        {
            if (!(controller is Building_REController))
                return Enumerable.Empty<Map>();
            return RENetworks.All.Where(c => c.bridgedController == controller).Select(c => c.map).Distinct().ToList();
        }
    }

    // ───────── 插卡 ─────────

    public class FloatMenuOptionProvider_InsertSyncCard : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Thing clickedThing, FloatMenuContext context)
        {
            Pawn pawn = context.FirstSelectedPawn;
            return clickedThing is Building_REQuantumBridge bridge && pawn != null ? Options(pawn, bridge) : Enumerable.Empty<FloatMenuOption>();
        }

        internal static IEnumerable<FloatMenuOption> Options(Pawn pawn, Building_REQuantumBridge bridge)
        {
            if (!pawn.IsColonistPlayerControlled || bridge.Faction != pawn.Faction)
                yield break;
            string insert = "RWARE_InsertCard".Translate();
            string reason = null;
            if (bridge.Card != null)
                reason = "RWARE_ReasonHasCard".Translate();
            else if (bridge.IsForbidden(pawn))
                reason = "RWARE_ReasonForbidden".Translate();
            else if (!pawn.CanReach(bridge, PathEndMode.Touch, Danger.Deadly))
                reason = "RWARE_ReasonUnreachable".Translate();
            else if (!pawn.CanReserve(bridge))
                reason = "RWARE_ReasonInUse".Translate();
            if (reason != null)
            {
                yield return new FloatMenuOption(insert + ": " + reason, null);
                yield break;
            }
            List<Thing> cards = pawn.Map.listerThings.ThingsOfDef(REDefOf.RWARE_SyncCard)
                .Where(c => c.Spawned && !c.IsForbidden(pawn) && !c.Position.Fogged(c.Map) && pawn.CanReserveAndReach(c, PathEndMode.ClosestTouch, Danger.Deadly))
                .OrderBy(c => c.Position.DistanceToSquared(bridge.Position)).Take(8).ToList();
            if (cards.Count == 0)
            {
                yield return new FloatMenuOption(insert + ": " + "RWARE_ReasonNoCard".Translate(), null);
                yield break;
            }
            foreach (Thing card in cards)
            {
                Thing chosen = card;
                yield return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption("RWARE_InsertCardNamed".Translate(card.LabelCap), () =>
                {
                    Job job = JobMaker.MakeJob(REDefOf.RWARE_InsertSyncCard, chosen, bridge);
                    job.count = 1;
                    pawn.jobs.TryTakeOrderedJob(job, JobTag.MiscWork);
                }), pawn, bridge);
            }
        }
    }

    public class JobDriver_InsertSyncCard : JobDriver
    {
        private Building_REQuantumBridge Bridge => job.GetTarget(TargetIndex.B).Thing as Building_REQuantumBridge;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed) && pawn.Reserve(job.targetB, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.B);
            this.FailOn(() => Bridge.Card != null);
            job.count = 1;
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch).FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
            yield return Toils_General.Wait(60, TargetIndex.B).WithProgressBarToilDelay(TargetIndex.B);
            Toil insert = ToilMaker.MakeToil("InsertSyncCard");
            insert.initAction = () =>
            {
                Thing carried = pawn.carryTracker.CarriedThing;
                if (carried == null || !Bridge.TryInsert(carried))
                    EndJobWith(JobCondition.Incompletable);
            };
            insert.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return insert;
        }
    }
}
