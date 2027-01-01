using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>放置 RE 建築時顯示線纜網路的疊加圖層，裝置再畫出會連到哪一個連接點。</summary>
    public class PlaceWorker_RENode : PlaceWorker
    {
        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
        {
            RENetworks.RequestOverlay();
            CompProperties_RENode node = def.GetCompProperties<CompProperties_RENode>();
            Map map = Find.CurrentMap;
            if (node == null || node.isTransmitter || map == null || !center.InBounds(map))
                return;
            RENetworks.EnsureFresh();
            IntVec3 from = def.building != null && def.building.isAttachment
                ? GenConstruct.GetWallAttachedTo(center, rot, map)?.Position ?? center
                : center;
            CompRENode target = map.GetComponent<MapComponent_RENetwork>()?.NearestTransmitter(from);
            if (target != null)
                PowerNetGraphics.RenderAnticipatedWirePieceConnecting(center, rot, def.Size, target.parent);
        }
    }

    /// <summary>RE 線纜：同一格只能有一條，和原版電線可以疊在一起。</summary>
    public class PlaceWorker_RECable : PlaceWorker_RENode
    {
        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            foreach (Thing other in loc.GetThingList(map))
            {
                if (other == thingToIgnore || GenConstruct.CanReplace(checkingDef, other.def))
                    continue;
                var built = GenConstruct.BuiltDefOf(other.def) as ThingDef;
                CompProperties_RENode node = built?.GetCompProperties<CompProperties_RENode>();
                // 控制器和量子橋自己就是連接點，下面不用再拉線
                if (node != null && node.isTransmitter)
                    return false;
            }
            return true;
        }
    }

    /// <summary>牆掛面板：和原版的牆掛規則相同，但可以直接放在要替換的舊終端上。</summary>
    public class PlaceWorker_REWallPanel : PlaceWorker_RENode
    {
        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            foreach (Thing other in loc.GetThingList(map))
            {
                if (other == thingToIgnore || !(GenConstruct.BuiltDefOf(other.def) is ThingDef built) || built.building == null)
                    continue;
                if (built.Fillage == FillCategory.Full)
                    return false;
                if (built.building.isAttachment && other.Rotation == rot && !GenConstruct.CanReplace(checkingDef, other.def))
                    return "SomethingPlacedOnThisWall".Translate();
            }
            IntVec3 wall = loc + GenAdj.CardinalDirections[rot.AsInt];
            if (!wall.InBounds(map))
                return false;
            bool unsupported = false;
            foreach (Thing other in wall.GetThingList(map))
            {
                if (!(GenConstruct.BuiltDefOf(other.def) is ThingDef built) || built.building == null)
                    continue;
                if (!built.building.supportsWallAttachments)
                    unsupported = true;
                else if (built.Fillage == FillCategory.Full)
                    return true;
            }
            return (unsupported ? "CannotSupportAttachment" : "MustPlaceOnWall").Translate();
        }
    }
}
