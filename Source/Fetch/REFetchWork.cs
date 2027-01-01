using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Utility;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub.AppliedRimEnergy
{
    // ───────── 治療 ─────────

    [HarmonyPatch]
    internal static class Patch_Tend
    {
        [HarmonyPatch(typeof(WorkGiver_Tend), nameof(WorkGiver_Tend.JobOnThing)), HarmonyPostfix]
        private static void Tend(WorkGiver_Tend __instance, Pawn pawn, Thing t, ref Job __result)
        {
            if (__result?.def == JobDefOf.TendPatient)
                __result = Convert(pawn, t as Pawn, t, __instance.def, __result);
        }

        [HarmonyPatch(typeof(WorkGiver_TendEntity), nameof(WorkGiver_TendEntity.JobOnThing)), HarmonyPostfix]
        private static void TendEntity(WorkGiver_TendEntity __instance, Pawn pawn, Thing t, ref Job __result)
        {
            if (__result != null)
                __result = Convert(pawn, WorkGiver_TendEntity.GetTendableEnityFromPotentialPlatform(t), t, __instance.def, __result);
        }

        internal static Job Convert(Pawn doctor, Pawn patient, Thing target, WorkGiverDef workGiver, Job job)
        {
            if (patient == null || !REFetch.Ready(doctor))
                return job;
            MedicalCareCategory care = patient.playerSettings?.medCare ?? MedicalCareCategory.NoMeds;
            int count = care <= MedicalCareCategory.NoMeds ? 0 : Medicine.GetMedicineCountToFullyHeal(patient);
            if (count <= 0)
                return job;
            if (!REFetch.TryFindBest(doctor, m => m.def.IsMedicine && care.AllowsMedicine(m.def), out FetchPick pick, Potency, patient.PositionHeld))
                return job;
            Thing physical = job.targetB.Thing;
            if (!REFetch.Better(doctor, pick, physical, physical == null ? 0f : Potency(physical), 0.0001f, patient.PositionHeld))
                return job;
            return REFetch.MakeJob(pick, REDefOf.RWARE_FetchToInventory, count, target, workGiver) ?? job;
        }

        private static float Potency(Thing medicine) => medicine.def.GetStatValueAbstract(StatDefOf.MedicalPotency);
    }

    // ───────── 建造 ─────────

    [HarmonyPatch(typeof(ItemAvailability), nameof(ItemAvailability.ThingsAvailableAnywhere))]
    internal static class Patch_ItemAvailability
    {
        private static void Postfix(ThingDef need, int amount, Pawn pawn, ref bool __result)
        {
            if (__result || pawn?.Map == null)
                return;
            int digital = REFetch.AvailableCount(pawn, need);
            if (digital <= 0)
                return;
            int total = digital;
            List<Thing> things = pawn.Map.listerThings.ThingsOfDef(need);
            for (int i = 0; i < things.Count && total < amount; i++)
            {
                if (!things[i].IsForbidden(pawn))
                    total += things[i].stackCount;
            }
            __result = total >= amount;
        }
    }

    [HarmonyPatch(typeof(WorkGiver_ConstructDeliverResources), "ResourceDeliverJobFor")]
    internal static class Patch_WorkGiver_ConstructDeliverResources
    {
        private static void Postfix(WorkGiver_ConstructDeliverResources __instance, Pawn pawn, IConstructible c, bool forced, ref Job __result)
        {
            if (__result != null && __result.def != JobDefOf.HaulToContainer || c is Blueprint_Install || !(c is Thing target) || !REFetch.Ready(pawn))
                return;
            Thing physical = __result?.targetA.Thing;
            if (physical != null && !physical.Spawned)
                return;
            foreach (ThingDefCountClass need in c.TotalMaterialCost())
            {
                if (physical != null && need.thingDef != physical.def)
                    continue;
                int missing = forced || !(c is IHaulEnroute enroute) ? c.ThingCountNeeded(need.thingDef) : enroute.GetSpaceRemainingWithEnroute(need.thingDef, pawn);
                if (missing <= 0)
                    continue;
                missing -= REFetch.IncomingFor(target, t => t.def == need.thingDef, pawn);
                if (!pawn.Map.itemAvailability.ThingsAvailableAnywhere(need.thingDef, missing, pawn))
                    return;
                if (missing <= 0)
                    continue;
                if (!REFetch.TryFindBest(pawn, t => t.def == need.thingDef, out FetchPick pick, null, target.Position))
                {
                    if (physical == null)
                        continue;
                    return;
                }
                if (!REFetch.Better(pawn, pick, physical, 0f, 0f, target.Position))
                    return;
                int count = Mathf.Min(missing, pawn.carryTracker.MaxStackSpaceEver(need.thingDef));
                __result = REFetch.MakeJob(pick, REDefOf.RWARE_FetchToHands, count, target, __instance.def) ?? __result;
                return;
            }
        }
    }

    // ───────── 隨身攜帶 ─────────

    [HarmonyPatch(typeof(JobGiver_TakeForInventoryStock), "TryGiveJob")]
    internal static class Patch_JobGiver_TakeForInventoryStock
    {
        private static void Prefix(Pawn pawn, out bool __state) => __state = pawn.mindState != null && Find.TickManager.TicksGame >= pawn.mindState.nextInventoryStockTick;

        private static void Postfix(Pawn pawn, bool __state, ref Job __result)
        {
            if (!__state || pawn.inventoryStock == null || !REFetch.Ready(pawn) || pawn.inventory.UnloadEverything || !pawn.inventoryStock.AnyThingsRequiredNow())
                return;
            Thing physical = __result?.targetA.Thing;
            foreach (InventoryStockEntry entry in pawn.inventoryStock.stockEntries.Values)
            {
                int missing = entry.count - pawn.inventory.Count(entry.thingDef);
                if (missing <= 0 || physical != null && physical.def != entry.thingDef)
                    continue;
                if (!REFetch.TryFindBest(pawn, t => t.def == entry.thingDef, out FetchPick pick) || !REFetch.Better(pawn, pick, physical, 0f, 0f, null))
                    continue;
                Job job = REFetch.MakeJob(pick, REDefOf.RWARE_FetchToInventory, missing);
                if (job == null)
                    continue;
                __result = job;
                // 拿完之後馬上再檢查一次，其他項目也可能要補
                pawn.mindState.nextInventoryStockTick = Find.TickManager.TicksGame;
                return;
            }
        }
    }

    [HarmonyPatch(typeof(JobGiver_MoveDrugsToInventory), "TryGiveJob")]
    internal static class Patch_JobGiver_MoveDrugsToInventory
    {
        private static void Postfix(Pawn pawn, ref Job __result)
        {
            DrugPolicy policy = pawn.drugs?.CurrentPolicy;
            if (policy == null || !REFetch.Ready(pawn))
                return;
            Thing physical = __result?.targetA.Thing;
            for (int i = 0; i < policy.Count; i++)
            {
                ThingDef drug = policy[i].drug;
                if (physical != null && physical.def != drug || !pawn.drugs.AllowedToTakeToInventory(drug))
                    continue;
                int missing = policy[i].takeToInventory - pawn.inventory.innerContainer.TotalStackCountOfDef(drug);
                if (missing <= 0 || !REFetch.TryFindBest(pawn, t => t.def == drug, out FetchPick pick) || !REFetch.Better(pawn, pick, physical, 0f, 0f, null))
                    continue;
                __result = REFetch.MakeJob(pick, REDefOf.RWARE_FetchToInventory, missing) ?? __result;
                return;
            }
        }
    }

    // ───────── 加燃料 ─────────

    [HarmonyPatch(typeof(RefuelWorkGiverUtility))]
    internal static class Patch_RefuelWorkGiverUtility
    {
        [HarmonyPatch("FindBestFuel"), HarmonyPostfix]
        private static void Find(Pawn pawn, Thing refuelable, ref Thing __result)
        {
            CompRefuelable comp = refuelable.TryGetComp<CompRefuelable>();
            // 一次加滿型要湊齊所有燃料，照原版只用地圖上的
            if (comp == null || comp.Props.atomicFueling)
                return;
            ThingFilter filter = comp.Props.fuelFilter;
            __result = REFetch.ProxyIfBetter(pawn, __result, filter.Allows, null, refuelable.Position);
        }

        [HarmonyPatch(nameof(RefuelWorkGiverUtility.RefuelJob)), HarmonyPostfix]
        private static void Convert(Pawn pawn, Thing t, ref Job __result)
        {
            if (__result?.targetB.Thing != null)
                __result = REFetch.ConvertJob(pawn, __result, TargetIndex.B, REDefOf.RWARE_FetchToRefuel, t.TryGetComp<CompRefuelable>().GetFuelCountToFullyRefuel(), t);
        }
    }

    // ───────── 藥物、娛樂、血原質 ─────────

    [HarmonyPatch]
    internal static class Patch_DrugFinders
    {
        private static readonly MethodInfo policyValidator = AccessTools.Method(typeof(JobGiver_TakeDrugsForDrugPolicy), "DrugValidator");
        private static readonly MethodInfo needValidator = AccessTools.Method(typeof(JobGiver_SatisfyChemicalNeed), "DrugValidator");
        private static readonly MethodInfo dependencyValidator = AccessTools.Method(typeof(JobGiver_SatifyChemicalDependency), "DrugValidator");

        [HarmonyPatch(typeof(JobGiver_TakeDrugsForDrugPolicy), "FindDrugFor"), HarmonyPostfix]
        private static void Policy(JobGiver_TakeDrugsForDrugPolicy __instance, Pawn pawn, ThingDef drugDef, ref Thing __result)
            => __result = REFetch.ProxyIfBetter(pawn, __result, t => t.def == drugDef && (bool)policyValidator.Invoke(__instance, new object[] { pawn, t }));

        [HarmonyPatch(typeof(JobGiver_SatisfyChemicalNeed), "FindDrugFor"), HarmonyPostfix]
        private static void Need(Pawn pawn, Need_Chemical need, ref Thing __result)
        {
            Hediff_Addiction addiction = need.AddictionHediff;
            if (addiction != null)
                __result = REFetch.ProxyIfBetter(pawn, __result, t => t.def.IsDrug && (bool)needValidator.Invoke(null, new object[] { pawn, addiction, t }));
        }

        [HarmonyPatch(typeof(JobGiver_SatifyChemicalDependency), "FindDrugFor"), HarmonyPostfix]
        private static void Dependency(Pawn pawn, Hediff_ChemicalDependency dependency, ref Thing __result)
            => __result = REFetch.ProxyIfBetter(pawn, __result, t => t.def.IsDrug && (bool)dependencyValidator.Invoke(null, new object[] { pawn, dependency, t }));

        [HarmonyPatch(typeof(JobGiver_GetHemogen), "GetHemogenPack"), HarmonyPostfix]
        private static void Hemogen(Pawn pawn, ref Thing __result)
            => __result = REFetch.ProxyIfBetter(pawn, __result, t => t.def == ThingDefOf.HemogenPack);
    }

    [HarmonyPatch]
    internal static class Patch_IngestJobs
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(JobGiver_TakeDrugsForDrugPolicy), "TryGiveJob");
            yield return AccessTools.Method(typeof(JobGiver_SatisfyChemicalNeed), "TryGiveJob");
            yield return AccessTools.Method(typeof(JobGiver_SatifyChemicalDependency), "TryGiveJob");
            yield return AccessTools.Method(typeof(JobGiver_GetHemogen), "TryGiveJob");
            yield return AccessTools.Method(typeof(JoyGiver_Ingest), "CreateIngestJob");
            yield return AccessTools.Method(typeof(JoyGiver_TakeDrug), "CreateIngestJob");
        }

        private static void Postfix(Pawn pawn, ref Job __result)
            => __result = REFetch.ConvertJob(pawn, __result, TargetIndex.A, REDefOf.RWARE_FetchToIngest, __result?.count ?? 0);
    }

    [HarmonyPatch]
    internal static class Patch_JoyGiver_BestIngestItem
    {
        private static readonly MethodInfo canIngest = AccessTools.Method(typeof(JoyGiver_Ingest), "CanIngestForJoy");
        private static readonly MethodInfo inSearchSet = AccessTools.Method(typeof(JoyGiver_Ingest), "SearchSetWouldInclude");

        [HarmonyPatch(typeof(JoyGiver_Ingest), "BestIngestItem"), HarmonyPostfix]
        private static void Snack(JoyGiver_Ingest __instance, Pawn pawn, Predicate<Thing> extraValidator, ref Thing __result)
        {
            // 聚會時只能用場地裡的，不離開場地去終端
            if (extraValidator == null)
                __result = REFetch.ProxyIfBetter(pawn, __result, t => (bool)inSearchSet.Invoke(__instance, new object[] { t }) && (bool)canIngest.Invoke(__instance, new object[] { pawn, t }));
        }

        [HarmonyPatch(typeof(JoyGiver_TakeDrug), "BestIngestItem"), HarmonyPostfix]
        private static void Drug(JoyGiver_TakeDrug __instance, Pawn pawn, Predicate<Thing> extraValidator, ref Thing __result)
        {
            if (extraValidator != null || pawn.drugs == null)
                return;
            __result = REFetch.ProxyIfBetter(pawn, __result, t => t.def.ingestible != null && t.def.ingestible.drugCategory != DrugCategory.None
                && (bool)canIngest.Invoke(__instance, new object[] { pawn, t }));
        }
    }

    // ───────── 換衣服 ─────────

    [HarmonyPatch(typeof(JobGiver_OptimizeApparel), "TryGiveJob")]
    internal static class Patch_JobGiver_OptimizeApparel_TryGiveJob
    {
        private static readonly AccessTools.FieldRef<NeededWarmth> neededWarmth = AccessTools.StaticFieldRefAccess<NeededWarmth>(AccessTools.Field(typeof(JobGiver_OptimizeApparel), "neededWarmth"));

        private static void Prefix(Pawn pawn, out bool __state) => __state = pawn.mindState != null && Find.TickManager.TicksGame >= pawn.mindState.nextApparelOptimizeTick;

        private static void Postfix(Pawn pawn, bool __state, ref Job __result)
        {
            if (!__state || __result != null && __result.def != JobDefOf.Wear || pawn.outfits == null || pawn.apparel == null || !REFetch.Ready(pawn) || pawn.IsQuestLodger()
                || pawn.IsMutant && pawn.mutant.Def.disableApparel)
                return;
            ApparelPolicy policy = pawn.outfits.CurrentApparelPolicy;
            neededWarmth() = PawnApparelGenerator.CalculateNeededWarmth(pawn, pawn.Map.TileInfo.tile, GenLocalDate.Twelfth(pawn));
            List<float> worn = pawn.apparel.WornApparel.Select(a => JobGiver_OptimizeApparel.ApparelScoreRaw(pawn, a)).ToList();
            float Gain(Thing t) => JobGiver_OptimizeApparel.ApparelScoreGain(pawn, (Apparel)t, worn);
            if (!REFetch.TryFindBest(pawn, t => t is Apparel apparel && CanWear(pawn, apparel, policy) && Gain(t) >= 0.05f, out FetchPick pick, Gain))
                return;
            Thing physical = __result?.targetA.Thing;
            if (!REFetch.Better(pawn, pick, physical, physical is Apparel ? Gain(physical) : 0f, 0.05f, null))
                return;
            __result = REFetch.MakeJob(pick, REDefOf.RWARE_FetchToWear, 1) ?? __result;
        }

        private static bool CanWear(Pawn pawn, Apparel apparel, ApparelPolicy policy)
        {
            return policy.filter.Allows(apparel) && (apparel.def.apparel.gender == Gender.None || apparel.def.apparel.gender == pawn.gender)
                && (!CompBiocodable.IsBiocoded(apparel) || CompBiocodable.IsBiocodedFor(apparel, pawn)) && ApparelUtility.HasPartsToWear(pawn, apparel.def)
                && apparel.def.apparel.developmentalStageFilter.Has(pawn.DevelopmentalStage) && EquipmentUtility.CanEquip(apparel, pawn);
        }
    }

    // ───────── 裝填 ─────────

    [HarmonyPatch(typeof(JobGiver_Reload), "TryGiveJob")]
    internal static class Patch_JobGiver_Reload
    {
        private static void Postfix(Pawn pawn, ref Job __result)
        {
            if (!REFetch.Ready(pawn))
                return;
            IReloadableComp comp = ReloadableUtility.FindSomeReloadableComponent(pawn, false);
            if (comp?.AmmoDef == null)
                return;
            int room = pawn.carryTracker.MaxStackSpaceEver(comp.AmmoDef);
            int min = comp.MinAmmoNeeded(false);
            if (room < min || !REFetch.TryFindBest(pawn, t => t.def == comp.AmmoDef, out FetchPick pick) || pick.available < min)
                return;
            Thing physical = __result == null ? null : __result.targetQueueB.NullOrEmpty() ? __result.targetB.Thing : __result.targetQueueB[0].Thing;
            if (__result != null && physical == null || !REFetch.Better(pawn, pick, physical, 0f, 0f, null))
                return;
            __result = REFetch.MakeJob(pick, REDefOf.RWARE_FetchToReload, Mathf.Min(comp.MaxAmmoNeeded(false), room), comp.ReloadableThing) ?? __result;
        }
    }
}
