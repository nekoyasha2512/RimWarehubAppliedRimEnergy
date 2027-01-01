using System.Collections.Generic;
using System.Text;
using RimWorld;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>
    /// RE 終端：本體的牆掛終端，網路由線纜決定，存入與取出包含數位儲存和儲存匯流排接的容器。
    /// 重新實作 IWarehubNetworkMember，讓本體的「連結」按鈕改不了網路。
    /// </summary>
    public class Building_RETerminal : Building_WarehubTerminal, IWarehubNetworkMember
    {
        private CompRENode node;

        public CompRENode Node => node ??= GetComp<CompRENode>();

        int IWarehubNetworkMember.NetworkId
        {
            get => base.NetworkId;
            set { }
        }

        internal void SetCircuitNetwork(int id)
        {
            base.NetworkId = id;
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            RENetworks.SetDirty();
        }

        public override string UnusableReason() => Spawned ? Node.UnusableReason() : (string)"RWARE_NoController".Translate();

        public override bool HaulDestinationEnabled
        {
            get
            {
                RENetworks.EnsureFresh();
                return Spawned && Node.Online && base.HaulDestinationEnabled;
            }
        }

        public override bool Accepts(Thing t)
        {
            if (t == null || !HaulDestinationEnabled || !GetStoreSettings().AllowedToAccept(t))
                return false;
            if (t.Spawned)
            {
                if (WarehubUtility.WarehubAt(t.Position, t.Map) != null || REDigital.InNetworkContainer(NetworkId, t))
                    return false;
                // 輸出匯流排剛放出來的東西不收回去，否則會一直循環
                if (Building_REOutputBus.OnOutputCell(NetworkId, t.Position, t.Map))
                    return false;
            }
            return REDigital.CanDeposit(NetworkId, t, Map, Position);
        }

        protected override int DepositToNetwork(Thing t) => REDigital.Deposit(NetworkId, t, Map, Position);

        public override int Extract(WarehubEntryKey key, int count, bool forbid, List<Thing> placed = null)
        {
            if (!Spawned || !CanExtract)
                return 0;
            return REDigital.Extract(NetworkId, key, count, Map, Position, forbid, placed);
        }

        public override void OpenUI()
        {
            string reason = UnusableReason();
            if (reason != null)
            {
                Messages.Message(reason, this, MessageTypeDefOf.RejectInput, false);
                return;
            }
            Find.WindowStack.Add(new Dialog_WarehubContents(new RENetworkItemSource(NetworkId), this));
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                // 網路由線纜決定，沒有連結按鈕
                if (!(gizmo is Command_WarehubGrouped))
                    yield return gizmo;
            }
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder(base.GetInspectString());
            if (Spawned && (Node.Circuit == null || Node.Circuit.Controller == null))
                sb.AppendInNewLine(Node.UnusableReason());
            return sb.ToString();
        }
    }
}
