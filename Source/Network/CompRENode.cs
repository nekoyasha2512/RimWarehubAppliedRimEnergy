using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    public class CompProperties_RENode : CompProperties
    {
        /// <summary>連接點：線纜、控制器、量子橋。其他是裝置，連到範圍內最近的連接點。</summary>
        public bool isTransmitter;
        /// <summary>由 RE 控制器代付的耗電（W）。</summary>
        public float powerDraw;

        public CompProperties_RENode()
        {
            compClass = typeof(CompRENode);
        }

        public override IEnumerable<StatDrawEntry> SpecialDisplayStats(StatRequest req)
        {
            foreach (StatDrawEntry entry in base.SpecialDisplayStats(req))
                yield return entry;
            if (powerDraw > 0f)
            {
                yield return new StatDrawEntry(StatCategoryDefOf.Building, "RWARE_StatPowerDraw".Translate(), powerDraw.ToString("F0") + " W",
                    "RWARE_StatPowerDrawDesc".Translate(), 5000);
            }
        }
    }

    /// <summary>耗電會變動的裝置（例：驅動陣列加上每個單元）。</summary>
    public interface IREPowerDraw
    {
        float REPowerDraw { get; }
    }

    /// <summary>RE 線纜網路的節點。</summary>
    public class CompRENode : ThingComp
    {
        public const int ConnectRange = 6;

        private Thing connectParent;
        internal RECircuit circuit;

        public CompProperties_RENode Props => (CompProperties_RENode)props;

        public bool IsTransmitter => Props.isTransmitter;

        /// <summary>裝置連到的連接點。</summary>
        public Thing ConnectParent => connectParent;

        /// <summary>所在的線纜網路；裝置沒有連上任何連接點時是 null。</summary>
        public RECircuit Circuit
        {
            get
            {
                RENetworks.EnsureFresh();
                return circuit;
            }
        }

        public bool Online => Circuit?.Online ?? false;

        public int NetworkId => Circuit?.NetworkId ?? 0;

        public float PowerDraw => parent is IREPowerDraw variable ? variable.REPowerDraw : Props.powerDraw;

        /// <summary>計算距離的中心：牆掛裝置用所掛的牆。</summary>
        public IntVec3 ConnectCenter => GenConstruct.GetWallAttachedTo(parent)?.Position ?? parent.Position;

        /// <summary>不能使用的原因，可以使用時是 null。</summary>
        public string UnusableReason()
        {
            RECircuit c = Circuit;
            if (c == null)
                return "RWARE_NoController".Translate();
            if (c.Conflict)
                return "RWARE_NetworkConflict".Translate();
            if (c.Controller == null)
                return "RWARE_NoController".Translate();
            return c.Online ? null : (string)"RimWarehub_NetworkOffline".Translate(c.Controller.NetworkName);
        }

        /// <summary>資訊欄的網路那一行。</summary>
        public string InspectLine()
        {
            RECircuit c = Circuit;
            return c != null && c.Online ? (string)"RimWarehub_NetworkNameLine".Translate(c.Controller.NetworkName) : UnusableReason();
        }

        internal void SetConnectParent(Thing thing)
        {
            if (connectParent == thing)
                return;
            connectParent = thing;
            if (parent.Spawned)
                parent.DirtyMapMesh(parent.Map);
        }

        internal bool ConnectionValid()
        {
            return connectParent != null && connectParent.Spawned && connectParent.Map == parent.Map
                && connectParent.TryGetComp<CompRENode>()?.IsTransmitter == true;
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            parent.Map.GetComponent<MapComponent_RENetwork>()?.Register(this);
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            base.PostDeSpawn(map, mode);
            map.GetComponent<MapComponent_RENetwork>()?.Deregister(this);
            circuit = null;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            if (!Props.isTransmitter)
                Scribe_References.Look(ref connectParent, "rwareConnectParent");
        }

        public override void PostPrintOnto(SectionLayer layer)
        {
            base.PostPrintOnto(layer);
            if (!IsTransmitter && ConnectionValid())
                REGraphics.PrintWire(layer, parent, connectParent);
        }

        public override void PostDrawExtraSelectionOverlays()
        {
            base.PostDrawExtraSelectionOverlays();
            RENetworks.RequestOverlay();
        }
    }

    [StaticConstructorOnStartup]
    public static class REGraphics
    {
        private static readonly Material WireMat = MaterialPool.MatFrom("Things/Special/Power/Wire", ShaderDatabase.Transparent, new Color(0.36f, 0.20f, 0.52f, 0.55f));
        private static readonly Material Running = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.25f, 0.85f, 0.35f, 0.4f));
        private static readonly Material Offline = SolidColorMaterials.SimpleSolidColorMaterial(new Color(1f, 0.55f, 0.1f, 0.4f));
        private static readonly Material NoController = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.9f, 0.15f, 0.15f, 0.4f));
        private static readonly Material Conflict = SolidColorMaterials.SimpleSolidColorMaterial(new Color(1f, 0.92f, 0.1f, 0.4f));

        internal static void PrintWire(SectionLayer layer, Thing a, Thing b)
        {
            Vector3 from = a.TrueCenter() + a.Graphic.DrawOffset(a.Rotation);
            Vector3 to = b.TrueCenter() + b.Graphic.DrawOffset(b.Rotation);
            Vector3 center = (from + to) / 2f;
            center.y = AltitudeLayer.SmallWire.AltitudeFor();
            Vector3 v = to - from;
            Printer_Plane.PrintPlane(layer, center, new Vector2(1f, v.MagnitudeHorizontal()), WireMat, v.AngleFlat());
        }

        /// <summary>疊加圖層的顏色：綠 = 運作中、橘 = 離線、紅 = 沒有控制器、黃 = 衝突。</summary>
        internal static Material OverlayMat(RECircuit circuit)
        {
            if (circuit == null)
                return NoController;
            if (circuit.Conflict)
                return Conflict;
            if (circuit.Controller == null)
                return NoController;
            return circuit.Online ? Running : Offline;
        }

        internal static void DrawOverlay(MapComponent_RENetwork network)
        {
            CellRect view = Find.CameraDriver.CurrentViewRect.ExpandedBy(1);
            float y = AltitudeLayer.MapDataOverlay.AltitudeFor();
            foreach (CompRENode node in network.Nodes)
            {
                Material mat = OverlayMat(node.circuit);
                foreach (IntVec3 cell in node.parent.OccupiedRect())
                {
                    if (view.Contains(cell))
                        Graphics.DrawMesh(MeshPool.plane10, cell.ToVector3ShiftedWithAltitude(y), Quaternion.identity, mat, 0);
                }
            }
        }
    }

    /// <summary>
    /// RE 線纜的貼圖：4×4 圖集，依四個方向的連接點選圖。不用原版的 linkFlags，免得和其他模組的自訂旗標撞在一起。
    /// </summary>
    public class Graphic_RECable : Graphic_Single
    {
        public override Material MatSingle => MaterialAtlasPool.SubMaterialFromAtlas(mat, LinkDirections.None);

        public override Material MatSingleFor(Thing thing) => MatLinked(thing);

        public override Material MatAt(Rot4 rot, Thing thing = null) => MatLinked(thing);

        public override void TryInsertIntoAtlas(TextureAtlasGroup groupKey)
        {
        }

        public override Graphic GetColoredVersion(Shader newShader, Color newColor, Color newColorTwo)
        {
            return GraphicDatabase.Get<Graphic_RECable>(path, newShader, drawSize, newColor, newColorTwo, data);
        }

        public override void Print(SectionLayer layer, Thing thing, float extraRotation)
        {
            Printer_Plane.PrintPlane(layer, thing.TrueCenter(), Vector2.one, MatLinked(thing), extraRotation);
            if (!thing.Spawned || thing.def.category != ThingCategory.Building)
                return;
            // 相鄰的是控制器或量子橋時，在它的格子裡多畫一段，線纜才會接到建築下面
            for (int i = 0; i < 4; i++)
            {
                IntVec3 cell = thing.Position + GenAdj.CardinalDirections[i];
                if (!cell.InBounds(thing.Map) || !LinksTo(cell, thing.Map, false, out bool cable) || cable)
                    continue;
                Vector3 center = cell.ToVector3ShiftedWithAltitude(thing.def.Altitude);
                var back = (LinkDirections)(1 << ((i + 2) % 4));
                Printer_Plane.PrintPlane(layer, center, Vector2.one, MaterialAtlasPool.SubMaterialFromAtlas(mat, back));
            }
        }

        private Material MatLinked(Thing thing)
        {
            int links = 0;
            if (thing != null && thing.Spawned)
            {
                bool blueprint = thing.def.category != ThingCategory.Building || thing is Blueprint || thing is Frame;
                for (int i = 0; i < 4; i++)
                {
                    IntVec3 cell = thing.Position + GenAdj.CardinalDirections[i];
                    if (cell.InBounds(thing.Map) && LinksTo(cell, thing.Map, blueprint, out _))
                        links |= 1 << i;
                }
            }
            return MaterialAtlasPool.SubMaterialFromAtlas(mat, (LinkDirections)links);
        }

        private static bool LinksTo(IntVec3 cell, Map map, bool includePlanned, out bool cable)
        {
            cable = false;
            bool found = false;
            foreach (Thing other in cell.GetThingList(map))
            {
                var def = (includePlanned ? GenConstruct.BuiltDefOf(other.def) : other.def) as ThingDef;
                CompProperties_RENode node = def?.GetCompProperties<CompProperties_RENode>();
                if (node == null || !node.isTransmitter)
                    continue;
                found = true;
                cable |= def.building != null && !def.building.isEdifice;
            }
            return found;
        }
    }
}
