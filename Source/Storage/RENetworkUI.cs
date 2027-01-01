using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>RE 終端與控制器的內容視窗：本體櫃子、數位、儲存匯流排接的容器。</summary>
    public class RENetworkItemSource : NetworkItemSource, IWarehubItemSource
    {
        public RENetworkItemSource(int networkId) : base(networkId)
        {
        }

        IEnumerable<Thing> IWarehubItemSource.Things => REDigital.AllThings(NetworkId);

        (int used, int total) IWarehubItemSource.Capacity
        {
            get
            {
                (int used, int total) cabinets = Capacity;
                (int used, int total) fields = REDigital.FieldUsage(NetworkId);
                return (cabinets.used + fields.used, cabinets.total + fields.total);
            }
        }

        string IWarehubItemSource.Label => Label;

        bool IWarehubItemSource.Valid => Valid;
    }

    internal static class RELocations
    {
        internal static List<Building_REDriveArray> Arrays(WarehubEntry entry)
            => entry.things.Select(t => CompREStorageUnit.Of(t)?.Array).Where(a => a != null).Distinct().ToList();

        /// <summary>所在的位置：本體櫃子、驅動陣列、儲存匯流排接的容器。</summary>
        internal static List<Thing> Of(int networkId, WarehubEntry entry)
        {
            var result = new List<Thing>(entry.Storages);
            result.AddRange(Arrays(entry));
            foreach (REContainer container in REContainer.Of(networkId))
            {
                if (entry.things.Any(container.Contains))
                    result.Add(container.Building);
            }
            return result.Distinct().ToList();
        }

        internal static string Label(int networkId, WarehubEntry entry)
        {
            List<Thing> places = Of(networkId, entry);
            return places.Count == 0 ? "" : places.Count == 1 ? places[0].LabelCap : (string)"RWARE_LocationMulti".Translate(places.Count);
        }
    }

    /// <summary>本體的位置欄只認得櫃子，畫 RE 網路的視窗時換成自己的。</summary>
    [HarmonyPatch(typeof(Dialog_WarehubContents))]
    internal static class Patch_Dialog_WarehubContents
    {
        private static RENetworkItemSource drawing;

        [HarmonyPatch(nameof(Dialog_WarehubContents.DoWindowContents)), HarmonyPrefix]
        private static void BeforeDraw(Dialog_WarehubContents __instance) => drawing = __instance.Source as RENetworkItemSource;

        [HarmonyPatch(nameof(Dialog_WarehubContents.DoWindowContents)), HarmonyFinalizer]
        private static void AfterDraw() => drawing = null;

        [HarmonyPatch("LocationLabel"), HarmonyPostfix]
        private static void Location(WarehubEntry entry, ref string __result)
        {
            if (drawing != null)
                __result = RELocations.Label(drawing.NetworkId, entry);
        }

        [HarmonyPatch(nameof(Dialog_WarehubContents.MenuOptions)), HarmonyPostfix]
        private static void Menu(Dialog_WarehubContents __instance, WarehubEntry entry, List<FloatMenuOption> __result)
        {
            if (!(__instance.Source is RENetworkItemSource))
                return;
            List<Building_REDriveArray> arrays = RELocations.Arrays(entry);
            if (arrays.Count == 0)
                return;
            var option = new FloatMenuOption("RWARE_SelectArray".Translate(), () => Select(__instance, arrays));
            // 放在最後的「資訊」前面
            __result.Insert(entry.First.Destroyed || __result.Count == 0 ? __result.Count : __result.Count - 1, option);
        }

        private static void Select(Dialog_WarehubContents dialog, List<Building_REDriveArray> arrays)
        {
            Building_REDriveArray target = arrays.FirstOrDefault(a => a.Map == Find.CurrentMap) ?? arrays[0];
            dialog.Close(false);
            CameraJumper.TryJump(target);
            Find.Selector.ClearSelection();
            foreach (Building_REDriveArray array in arrays.Where(a => a.Spawned && a.Map == Find.CurrentMap))
                Find.Selector.Select(array);
        }
    }
}
