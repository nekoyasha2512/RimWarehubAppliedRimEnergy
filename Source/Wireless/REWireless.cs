using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using RimWarehub.API;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub.AppliedRimEnergy
{
    public class CompProperties_REWireless : CompProperties
    {
        public CompProperties_REWireless()
        {
            compClass = typeof(CompREWireless);
        }
    }

    /// <summary>無線存取終端：綁定的網路記在物品上，換人戴也有效。</summary>
    public class CompREWireless : ThingComp
    {
        private int boundNetwork;

        public int BoundNetwork => boundNetwork;

        public void Bind(int networkId)
        {
            boundNetwork = networkId;
            REWireless.Reset();
        }

        public Pawn Wearer => (parent as Apparel)?.Wearer;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref boundNetwork, "rwareBoundNetwork");
        }

        public string StatusLine()
        {
            Building_WarehubController controller = REWireless.ControllerOf(boundNetwork);
            if (controller == null)
                return "RWARE_WirelessUnbound".Translate();
            string text = "RWARE_WirelessBound".Translate(controller.NetworkName);
            Pawn wearer = Wearer;
            return wearer == null ? text : text + "\n" + (REWireless.UnusableReason(wearer, this) ?? (string)"RWARE_WirelessReady".Translate());
        }

        public override string CompInspectStringExtra() => StatusLine();

        public override string CompTipStringExtra() => StatusLine();
    }

    /// <summary>無線取用的判斷、綁定、服裝方案。</summary>
    public static class REWireless
    {
        private static readonly Dictionary<int, int> usable = new Dictionary<int, int>();
        private static int usableTick = -1;

        internal static void Reset()
        {
            usable.Clear();
            usableTick = -1;
        }

        internal static Building_WarehubController ControllerOf(int networkId)
            => networkId > 0 ? WarehubNetworkManager.Instance?.GetNetwork(networkId) : null;

        /// <summary>戴著的無線存取終端。</summary>
        public static CompREWireless WornBy(Pawn pawn)
        {
            List<Apparel> worn = pawn?.apparel?.WornApparel;
            if (worn == null)
                return null;
            for (int i = 0; i < worn.Count; i++)
            {
                CompREWireless comp = worn[i].TryGetComp<CompREWireless>();
                if (comp != null)
                    return comp;
            }
            return null;
        }

        /// <summary>這座控制器的網路有運作中的發信器。同時是本體跨地圖交易的條件。</summary>
        public static bool HasActiveTransmitter(Building_WarehubController controller)
        {
            return controller is Building_REController && controller.IsOnline
                && RENetworks.DevicesOf<Building_RETransmitter>(controller.NetworkId).Any(t => t.Node.Online);
        }

        /// <summary>戴著但不能用的原因，可以用時是 null。</summary>
        public static string UnusableReason(Pawn pawn, CompREWireless wireless)
        {
            Building_WarehubController controller = ControllerOf(wireless.BoundNetwork);
            if (controller == null)
                return "RWARE_WirelessUnbound".Translate();
            if (!pawn.IsColonist)
                return "RWARE_WirelessColonistOnly".Translate();
            if (!controller.IsOnline)
                return "RimWarehub_NetworkOffline".Translate(controller.NetworkName);
            if (pawn.MapHeld != null && RimWarehubAPI.NetworkMaps(controller.NetworkId).Contains(pawn.MapHeld))
                return null;
            return HasActiveTransmitter(controller) ? null : (string)"RWARE_WirelessNoSignal".Translate();
        }

        /// <summary>小人現在可以無線取用的網路，沒有就是 0。</summary>
        public static int UsableNet(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned)
                return 0;
            int now = Find.TickManager.TicksGame;
            if (now != usableTick)
            {
                usable.Clear();
                usableTick = now;
            }
            if (usable.TryGetValue(pawn.thingIDNumber, out int id))
                return id;
            CompREWireless wireless = WornBy(pawn);
            id = wireless != null && wireless.BoundNetwork > 0 && UnusableReason(pawn, wireless) == null ? wireless.BoundNetwork : 0;
            usable[pawn.thingIDNumber] = id;
            return id;
        }

        internal static void ClearFrom(ApparelPolicy policy)
        {
            if (REDefOf.RWARE_WirelessTerminal != null)
                policy?.filter?.SetAllow(REDefOf.RWARE_WirelessTerminal, false);
        }

        internal static void ClearFromAllOutfits()
        {
            foreach (ApparelPolicy policy in Current.Game.outfitDatabase.AllOutfits)
                ClearFrom(policy);
        }
    }

    // ───────── 綁定 ─────────

    public class FloatMenuOptionProvider_BindWireless : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Thing clickedThing, FloatMenuContext context)
        {
            Pawn pawn = context.FirstSelectedPawn;
            FloatMenuOption option = clickedThing is Building_RETerminal terminal && pawn != null ? OptionFor(pawn, terminal) : null;
            return option == null ? Enumerable.Empty<FloatMenuOption>() : new[] { option };
        }

        internal static FloatMenuOption OptionFor(Pawn pawn, Building_RETerminal terminal)
        {
            CompREWireless wireless = REWireless.WornBy(pawn);
            if (wireless == null || !pawn.IsColonist || terminal.Faction != pawn.Faction)
                return null;
            string reason = terminal.UnusableReason();
            string network = REWireless.ControllerOf(terminal.NetworkId)?.NetworkName ?? "?";
            string label = "RWARE_BindWireless".Translate(network);
            if (reason == null && wireless.BoundNetwork == terminal.NetworkId)
                reason = "RWARE_ReasonAlreadyBound".Translate();
            if (reason == null && !pawn.CanReach(terminal, PathEndMode.Touch, Danger.Deadly))
                reason = "RWARE_ReasonUnreachable".Translate();
            if (reason != null)
                return new FloatMenuOption(label + ": " + reason, null);
            return new FloatMenuOption(label, () => pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(REDefOf.RWARE_BindWireless, terminal), JobTag.MiscWork));
        }
    }

    public class JobDriver_BindWireless : JobDriver
    {
        private Building_RETerminal Terminal => job.GetTarget(TargetIndex.A).Thing as Building_RETerminal;

        // 終端可以多人同時使用
        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => REWireless.WornBy(pawn) == null || Terminal.UnusableReason() != null);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Wait(60, TargetIndex.A).WithProgressBarToilDelay(TargetIndex.A);
            Toil bind = ToilMaker.MakeToil("BindWireless");
            bind.initAction = () =>
            {
                REWireless.WornBy(pawn).Bind(Terminal.NetworkId);
                Messages.Message("RWARE_WirelessBoundMessage".Translate(pawn.LabelShortCap, REWireless.ControllerOf(Terminal.NetworkId)?.NetworkName ?? "?"),
                    pawn, MessageTypeDefOf.TaskCompletion, false);
            };
            bind.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return bind;
        }
    }

    // ───────── 服裝方案：預設不勾，勾了才會自己去戴 ─────────

    [HarmonyPatch(typeof(OutfitDatabase))]
    internal static class Patch_OutfitDatabase
    {
        [HarmonyPatch("GenerateStartingOutfits"), HarmonyPostfix]
        private static void Starting(OutfitDatabase __instance)
        {
            foreach (ApparelPolicy policy in __instance.AllOutfits)
                REWireless.ClearFrom(policy);
        }

        [HarmonyPatch(nameof(OutfitDatabase.MakeNewOutfit)), HarmonyPostfix]
        private static void New(ApparelPolicy __result) => REWireless.ClearFrom(__result);
    }

    /// <summary>沒有防護與保暖的服裝分數太低，原版不會自己去戴，至少給 1 分。</summary>
    [HarmonyPatch(typeof(JobGiver_OptimizeApparel), nameof(JobGiver_OptimizeApparel.ApparelScoreRaw))]
    internal static class Patch_JobGiver_OptimizeApparel_ApparelScoreRaw
    {
        private static void Postfix(Apparel ap, ref float __result)
        {
            if (__result > -5f && __result < 1f && ap?.TryGetComp<CompREWireless>() != null)
                __result = 1f;
        }
    }

    // ───────── 發信器 ─────────

    /// <summary>RE 網路發信器：網路可以跨地圖交易，無線存取終端在其他地圖也能用。</summary>
    public class Building_RETransmitter : Building
    {
        private CompRENode node;

        public CompRENode Node => node ??= GetComp<CompRENode>();

        public override string GetInspectString()
        {
            var sb = new StringBuilder(base.GetInspectString());
            if (!Spawned)
                return sb.ToString();
            sb.AppendInNewLine(Node.InspectLine());
            sb.AppendInNewLine((Node.Online ? "RWARE_TransmitterOn" : "RWARE_TransmitterOff").Translate());
            return sb.ToString();
        }
    }
}
