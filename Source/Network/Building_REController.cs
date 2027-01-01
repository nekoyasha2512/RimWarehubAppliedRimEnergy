using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>RE 控制器：本體的控制器，加上電力與線纜網路。</summary>
    public class Building_REController : Building_WarehubController
    {
        private CompPowerTrader power;
        private CompRENode node;

        public CompRENode Node => node ??= GetComp<CompRENode>();

        public CompPowerTrader Power => power ??= GetComp<CompPowerTrader>();

        public RECircuit Circuit => Node?.Circuit;

        public override bool IsOnline => Spawned && (Power?.PowerOn ?? false) && Circuit != null && !Circuit.Conflict;

        /// <summary>代付的裝置耗電，含量子橋另一端沒有控制器的線纜網路。</summary>
        public float DevicePower
        {
            get
            {
                RECircuit own = Node?.circuit;
                if (own == null || own.Conflict)
                    return 0f;
                float total = 0f;
                foreach (MapComponent_RENetwork map in RENetworks.Maps)
                {
                    foreach (RECircuit circuit in map.Circuits)
                    {
                        if (circuit.Controller == this)
                            total += circuit.DevicePower;
                    }
                }
                return total;
            }
        }

        /// <summary>
        /// 耗電 = 自己的加上整個線纜網路的裝置。元件一定要用原版的 CompPowerTrader：
        /// 原版的 ThingDef.ConnectToPower 只認這個類別本身，子類別不會接上電網。
        /// </summary>
        internal void UpdatePower()
        {
            if (Power == null)
                return;
            float total = Power.Props.PowerConsumption + DevicePower;
            if (!Mathf.Approximately(Power.PowerOutput, -total))
                Power.PowerOutput = -total;
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            // 網路編號在上面才決定，之前算過的要重來
            RENetworks.SetDirty();
        }

        protected override void Tick()
        {
            base.Tick();
            if (this.IsHashIntervalTick(60))
                UpdatePower();
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                if (gizmo is Command_Action open && open.icon == WarehubTextures.OpenNetwork)
                    open.action = () => Find.WindowStack.Add(new Dialog_WarehubContents(new RENetworkItemSource(NetworkId)));
                yield return gizmo;
            }
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder(base.GetInspectString());
            if (!Spawned)
                return sb.ToString();
            if (Circuit != null && Circuit.Conflict)
                sb.AppendInNewLine("RWARE_NetworkConflict".Translate());
            (int used, int total) = REDigital.FieldUsage(NetworkId);
            if (total > 0)
                sb.AppendInNewLine("RWARE_DigitalUsage".Translate(used, total));
            return sb.ToString();
        }
    }
}
