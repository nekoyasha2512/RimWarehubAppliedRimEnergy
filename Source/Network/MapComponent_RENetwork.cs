using System.Collections.Generic;
using System.Linq;
using RimWarehub.API;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>一張地圖上相連的一組線纜，加上連到它的裝置。</summary>
    public class RECircuit
    {
        public readonly Map map;
        public readonly List<CompRENode> transmitters = new List<CompRENode>();
        public readonly List<CompRENode> devices = new List<CompRENode>();
        public readonly List<Building_REController> controllers = new List<Building_REController>();

        /// <summary>自己沒有控制器時，經由量子橋借用的控制器。</summary>
        public Building_REController bridgedController;

        public RECircuit(Map map)
        {
            this.map = map;
        }

        public bool Conflict => controllers.Count > 1;

        public Building_REController Controller => Conflict ? null : controllers.Count == 1 ? controllers[0] : bridgedController;

        public bool Online => Controller?.IsOnline ?? false;

        public int NetworkId => Controller?.NetworkId ?? 0;

        /// <summary>這組線纜上的裝置要控制器代付的電力（不含控制器自己）。</summary>
        public float DevicePower => devices.Sum(d => d.PowerDraw);
    }

    /// <summary>所有地圖的線纜網路。改變時只記下「要重算」，下一次有人問或下一個 tick 才重算。</summary>
    public static class RENetworks
    {
        private static bool dirty = true;
        private static bool working;
        private static int overlayFrame = -10;

        /// <summary>線纜網路每重算一次加一，給其他快取判斷用。</summary>
        public static int Version { get; private set; }

        internal static void Reset()
        {
            dirty = true;
            working = false;
            Version++;
        }

        public static IEnumerable<MapComponent_RENetwork> Maps
        {
            get
            {
                if (Current.Game == null)
                    yield break;
                List<Map> maps = Find.Maps;
                for (int i = 0; i < maps.Count; i++)
                {
                    MapComponent_RENetwork component = maps[i].GetComponent<MapComponent_RENetwork>();
                    if (component != null)
                        yield return component;
                }
            }
        }

        public static IEnumerable<RECircuit> All
        {
            get
            {
                EnsureFresh();
                return Maps.SelectMany(m => m.Circuits);
            }
        }

        /// <summary>屬於這個網路的線纜網路（含量子橋另一端）。</summary>
        public static IEnumerable<RECircuit> CircuitsOf(int networkId)
        {
            return networkId <= 0 ? Enumerable.Empty<RECircuit>() : All.Where(c => c.NetworkId == networkId);
        }

        /// <summary>這個網路上某種建築，網路離線時也列出。</summary>
        public static IEnumerable<T> DevicesOf<T>(int networkId) where T : Thing
        {
            return CircuitsOf(networkId).SelectMany(c => c.devices).Select(d => d.parent).OfType<T>();
        }

        public static void SetDirty() => dirty = true;

        public static void EnsureFresh()
        {
            if (!dirty || working || Current.Game == null)
                return;
            working = true;
            dirty = false;
            try
            {
                List<MapComponent_RENetwork> maps = Maps.ToList();
                foreach (MapComponent_RENetwork map in maps)
                    map.RebuildIfDirty();
                List<RECircuit> circuits = maps.SelectMany(m => m.Circuits).ToList();
                REBridges.Resolve(circuits);
                Version++;
                foreach (RECircuit circuit in circuits)
                {
                    foreach (CompRENode device in circuit.devices)
                        (device.parent as Building_RETerminal)?.SetCircuitNetwork(circuit.NetworkId);
                }
                foreach (MapComponent_RENetwork map in maps)
                {
                    foreach (CompRENode node in map.Nodes)
                    {
                        if (node.circuit == null)
                            (node.parent as Building_RETerminal)?.SetCircuitNetwork(0);
                    }
                }
                foreach (RECircuit circuit in circuits)
                {
                    foreach (Building_REController controller in circuit.controllers)
                        controller.UpdatePower();
                }
            }
            finally
            {
                working = false;
            }
            RimWarehubAPI.Notify_CapacityChanged(null);
        }

        internal static void Tick()
        {
            if (Find.TickManager.TicksGame % 30 == 0)
                REBridges.CheckPower();
            EnsureFresh();
        }

        /// <summary>這個畫格要顯示線纜網路的疊加圖層。</summary>
        public static void RequestOverlay() => overlayFrame = Time.frameCount;

        internal static bool OverlayRequested => Time.frameCount - overlayFrame <= 1;
    }

    /// <summary>一張地圖的節點與線纜網路。</summary>
    public class MapComponent_RENetwork : MapComponent
    {
        private readonly List<CompRENode> nodes = new List<CompRENode>();
        private readonly Dictionary<IntVec3, List<CompRENode>> transmitterGrid = new Dictionary<IntVec3, List<CompRENode>>();
        private readonly List<RECircuit> circuits = new List<RECircuit>();
        private bool dirty = true;

        public MapComponent_RENetwork(Map map) : base(map)
        {
        }

        public IReadOnlyList<CompRENode> Nodes => nodes;

        public IReadOnlyList<RECircuit> Circuits => circuits;

        internal void Register(CompRENode node)
        {
            if (!nodes.Contains(node))
                nodes.Add(node);
            Changed(node);
        }

        internal void Deregister(CompRENode node)
        {
            nodes.Remove(node);
            Changed(node);
        }

        private void Changed(CompRENode node)
        {
            dirty = true;
            RENetworks.SetDirty();
            if (!node.IsTransmitter)
                return;
            // 旁邊的線纜要換成連接這一格的圖
            foreach (IntVec3 cell in node.parent.OccupiedRect().ExpandedBy(1).ClipInsideMap(map))
                map.mapDrawer.MapMeshDirty(cell, MapMeshFlagDefOf.Things);
        }

        /// <summary>範圍內最近的連接點；一樣近時選較早建造的。</summary>
        public CompRENode NearestTransmitter(IntVec3 center)
        {
            CompRENode best = null;
            int bestDist = int.MaxValue;
            foreach (IntVec3 cell in CellRect.SingleCell(center).ExpandedBy(CompRENode.ConnectRange).ClipInsideMap(map))
            {
                if (!transmitterGrid.TryGetValue(cell, out List<CompRENode> here))
                    continue;
                int dist = cell.DistanceToSquared(center);
                foreach (CompRENode node in here)
                {
                    if (dist > bestDist || dist == bestDist && best != null && node.parent.thingIDNumber >= best.parent.thingIDNumber)
                        continue;
                    best = node;
                    bestDist = dist;
                }
            }
            return best;
        }

        internal void RebuildIfDirty()
        {
            if (!dirty)
                return;
            dirty = false;
            circuits.Clear();
            transmitterGrid.Clear();
            nodes.RemoveAll(n => n.parent == null || !n.parent.Spawned || n.parent.Map != map);
            nodes.SortBy(n => n.parent.thingIDNumber);
            foreach (CompRENode node in nodes)
            {
                node.circuit = null;
                if (!node.IsTransmitter)
                    continue;
                foreach (IntVec3 cell in node.parent.OccupiedRect())
                {
                    if (!transmitterGrid.TryGetValue(cell, out List<CompRENode> here))
                        transmitterGrid.Add(cell, here = new List<CompRENode>());
                    here.Add(node);
                }
            }
            foreach (CompRENode node in nodes)
            {
                if (node.IsTransmitter && node.circuit == null)
                    Flood(node);
            }
            foreach (CompRENode node in nodes)
            {
                if (node.IsTransmitter)
                    continue;
                if (!node.ConnectionValid())
                    node.SetConnectParent(NearestTransmitter(node.ConnectCenter)?.parent);
                node.circuit = node.ConnectParent?.TryGetComp<CompRENode>()?.circuit;
                node.circuit?.devices.Add(node);
            }
        }

        private void Flood(CompRENode start)
        {
            var circuit = new RECircuit(map);
            circuits.Add(circuit);
            var open = new Queue<CompRENode>();
            start.circuit = circuit;
            open.Enqueue(start);
            while (open.Count > 0)
            {
                CompRENode node = open.Dequeue();
                circuit.transmitters.Add(node);
                if (node.parent is Building_REController controller)
                    circuit.controllers.Add(controller);
                CellRect rect = node.parent.OccupiedRect();
                foreach (IntVec3 cell in rect)
                {
                    Visit(cell);
                    for (int i = 0; i < 4; i++)
                    {
                        IntVec3 next = cell + GenAdj.CardinalDirections[i];
                        if (!rect.Contains(next))
                            Visit(next);
                    }
                }
            }

            void Visit(IntVec3 cell)
            {
                if (!transmitterGrid.TryGetValue(cell, out List<CompRENode> here))
                    return;
                foreach (CompRENode other in here)
                {
                    if (other.circuit != null)
                        continue;
                    other.circuit = circuit;
                    open.Enqueue(other);
                }
            }
        }

        public override void MapComponentUpdate()
        {
            if (map == Find.CurrentMap && RENetworks.OverlayRequested && !WorldRendererUtility.WorldSelected)
            {
                RENetworks.EnsureFresh();
                REGraphics.DrawOverlay(this);
            }
        }

        public override void MapRemoved()
        {
            RENetworks.SetDirty();
        }
    }
}
