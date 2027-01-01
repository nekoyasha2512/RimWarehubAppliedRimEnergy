using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>儲存單元與同步卡永遠不疊。堆疊模組會把上限改大，這裡改回來。</summary>
    internal static class NoStackDefs
    {
        private static List<ThingDef> defs;

        internal static List<ThingDef> Defs
            => defs ??= DefDatabase<ThingDef>.AllDefs.Where(d => d.HasComp(typeof(CompREStorageUnit)) || d.HasComp(typeof(CompRESyncCard))).ToList();

        internal static void Enforce()
        {
            for (int i = 0; i < Defs.Count; i++)
            {
                if (Defs[i].stackLimit != 1)
                    Defs[i].stackLimit = 1;
            }
        }
    }

    /// <summary>資源統計加上這張地圖的驅動陣列（網路運作中）。</summary>
    [HarmonyPatch(typeof(ResourceCounter), nameof(ResourceCounter.UpdateResourceCounts))]
    internal static class Patch_ResourceCounter_UpdateResourceCounts
    {
        private static void Postfix(Map ___map, Dictionary<ThingDef, int> ___countedAmounts)
        {
            MapComponent_RENetwork network = ___map?.GetComponent<MapComponent_RENetwork>();
            if (network == null || network.Nodes.Count == 0)
                return;
            RENetworks.EnsureFresh();
            foreach (CompRENode node in network.Nodes)
            {
                if (!(node.parent is Building_REDriveArray array) || !node.Online)
                    continue;
                foreach (CompREStorageUnit unit in array.Units)
                {
                    foreach (Thing thing in unit.Contents.InnerListForReading)
                    {
                        Thing inner = thing.GetInnerIfMinified();
                        if (inner.def.CountAsResource && !inner.IsNotFresh() && ___countedAmounts.TryGetValue(inner.def, out int count))
                            ___countedAmounts[inner.def] = count + inner.stackCount;
                    }
                }
            }
        }
    }

    /// <summary>
    /// 製作單「做到 X 個」也數這張地圖的數位存量。原版數一般資源時用資源統計，上面已經加過；
    /// 武器、服裝或有限定品質耐久時改成逐件數地圖上的物品，數不到數位的，存進網路後會一直做下去。
    /// </summary>
    [HarmonyPatch(typeof(RecipeWorkerCounter), nameof(RecipeWorkerCounter.CountProducts))]
    internal static class Patch_RecipeWorkerCounter_CountProducts
    {
        private static void Postfix(RecipeWorkerCounter __instance, Bill_Production bill, ref int __result)
        {
            ThingDef product = __instance.recipe.products?.FirstOrDefault()?.thingDef;
            MapComponent_RENetwork network = bill.Map?.GetComponent<MapComponent_RENetwork>();
            if (product == null || network == null || network.Nodes.Count == 0 || bill.GetIncludeSlotGroup() != null || UsesResourceCounter(bill, product))
                return;
            RENetworks.EnsureFresh();
            foreach (CompRENode node in network.Nodes)
            {
                if (!(node.parent is Building_REDriveArray array) || !node.Online)
                    continue;
                foreach (CompREStorageUnit unit in array.Units)
                {
                    foreach (Thing thing in unit.Contents.InnerListForReading)
                    {
                        Thing inner = thing.GetInnerIfMinified();
                        if (__instance.CountValidThing(inner, bill, product))
                            __result += thing.stackCount * (inner == thing ? 1 : inner.stackCount);
                    }
                }
            }
        }

        /// <summary>和 RecipeWorkerCounter.CountProducts 的判斷相同。</summary>
        private static bool UsesResourceCounter(Bill_Production bill, ThingDef product)
        {
            return product.CountAsResource && !bill.includeEquipped && (bill.includeTainted || !product.IsApparel || !product.apparel.careIfWornByCorpse)
                && bill.hpRange.min == 0f && bill.hpRange.max == 1f && bill.qualityRange.min == QualityCategory.Awful
                && bill.qualityRange.max == QualityCategory.Legendary && !bill.limitToAllowedStuff;
        }
    }

    /// <summary>裡面有東西的儲存單元不能賣，免得不小心把內容一起賣掉。</summary>
    [HarmonyPatch(typeof(TradeUtility), nameof(TradeUtility.PlayerSellableNow))]
    internal static class Patch_TradeUtility_PlayerSellableNow
    {
        private static void Postfix(Thing t, ref bool __result)
        {
            if (__result && t.TryGetComp<CompREStorageUnit>() is CompREStorageUnit unit && !unit.Empty)
                __result = false;
        }
    }

    /// <summary>升級儲存單元時，裡面有東西的單元不能當材料。</summary>
    [HarmonyPatch(typeof(Bill), nameof(Bill.IsFixedOrAllowedIngredient), typeof(Thing))]
    internal static class Patch_Bill_IsFixedOrAllowedIngredient
    {
        private static void Postfix(Thing thing, ref bool __result)
        {
            if (__result && thing.TryGetComp<CompREStorageUnit>() is CompREStorageUnit unit && !unit.Empty)
                __result = false;
        }
    }
}
