using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub.AppliedRimEnergy
{
    internal static class REFoodRules
    {
        /// <summary>食物偏好分數差在這個範圍內算一樣好，改比路程。</summary>
        internal const float Margin = 12f;

        /// <summary>原版找食物的函式很多地方都在用，只有在這些工作裡才回傳數位食物。</summary>
        internal static int feedScope;
        internal static int animalScope;

        internal static bool CanEat(Pawn getter, Pawn eater, Thing food, bool desperate, FoodPreferability max = FoodPreferability.MealLavish)
        {
            ThingDef def = food.def;
            if (!def.IsNutritionGivingIngestible || def.IsCorpse || def.IsDrug || !food.IngestibleNow)
                return false;
            FoodPreferability preference = def.ingestible.preferability;
            if (preference > max || preference <= FoodPreferability.DesperateOnly && !desperate)
                return false;
            if (eater.DevelopmentalStage.Baby() && !def.ingestible.babiesCanIngest)
                return false;
            return eater.WillEat(food, getter);
        }

        internal static float Score(Pawn eater, Thing food, ThingDef foodDef = null) => FoodUtility.FoodOptimality(eater, food, foodDef ?? FoodUtility.GetFinalIngestibleDef(food), 0f);

        internal static bool Hungry(Pawn pawn) => pawn.needs.food.CurCategory == HungerCategory.Starving;
    }

    /// <summary>自己吃飯。</summary>
    [HarmonyPatch(typeof(JobGiver_GetFood), "TryGiveJob")]
    internal static class Patch_JobGiver_GetFood
    {
        private static void Postfix(Pawn pawn, HungerCategory ___minCategory, float ___maxLevelPercentage, ref Job __result)
        {
            Need_Food need = pawn.needs?.food;
            if (need == null || !pawn.RaceProps.Humanlike || pawn.DevelopmentalStage.Baby() || need.CurCategory < ___minCategory || need.CurLevelPercentage > ___maxLevelPercentage)
                return;
            if (pawn.IsMutant || !REFetch.Ready(pawn) || __result != null && __result.def != JobDefOf.Ingest)
                return;
            Thing physical = __result?.targetA.Thing;
            bool desperate = REFoodRules.Hungry(pawn);
            if (!REFetch.TryFindBest(pawn, t => REFoodRules.CanEat(pawn, pawn, t, desperate), out FetchPick pick, t => REFoodRules.Score(pawn, t)))
                return;
            if (!REFetch.Better(pawn, pick, physical, physical == null ? 0f : REFoodRules.Score(pawn, physical), REFoodRules.Margin, null))
                return;
            int count = FoodUtility.WillIngestStackCountOf(pawn, pick.thing.def, FoodUtility.GetNutrition(pawn, pick.thing, pick.thing.def));
            __result = REFetch.MakeJob(pick, REDefOf.RWARE_FetchToIngest, count) ?? __result;
        }
    }

    /// <summary>餵別人：原版找食物時，只在餵病人、送飯、餵囚犯這幾個工作裡才考慮數位的。</summary>
    [HarmonyPatch(typeof(FoodUtility), nameof(FoodUtility.TryFindBestFoodSourceFor))]
    internal static class Patch_FoodUtility_TryFindBestFoodSourceFor
    {
        private static void Postfix(Pawn getter, Pawn eater, bool desperate, ref Thing foodSource, ref ThingDef foodDef, ref bool __result)
        {
            if (REFoodRules.feedScope <= 0 || getter == eater)
                return;
            Thing found = REFetch.ProxyIfBetter(getter, __result ? foodSource : null, t => REFoodRules.CanEat(getter, eater, t, desperate),
                t => REFoodRules.Score(eater, t), eater.PositionHeld, REFoodRules.Margin);
            if (found == null || !REFetch.IsDigital(found))
                return;
            foodSource = found;
            foodDef = found.def;
            __result = true;
        }
    }

    [HarmonyPatch(typeof(WorkGiver_FeedPatient))]
    internal static class Patch_WorkGiver_FeedPatient
    {
        [HarmonyPatch("TryFindBestFoodSourceFor"), HarmonyPrefix]
        private static void Enter() => REFoodRules.feedScope++;

        [HarmonyPatch("TryFindBestFoodSourceFor"), HarmonyFinalizer]
        private static void Leave() => REFoodRules.feedScope--;

        [HarmonyPatch(nameof(WorkGiver_FeedPatient.JobOnThing)), HarmonyPostfix]
        private static void Convert(WorkGiver_FeedPatient __instance, Pawn pawn, Thing t, ref Job __result)
            => __result = REFetch.ConvertJob(pawn, __result, TargetIndex.A, REDefOf.RWARE_FetchToInventory, __result?.count ?? 0, t, __instance.def);
    }

    [HarmonyPatch(typeof(WorkGiver_Warden_DeliverFood), nameof(WorkGiver_Warden_DeliverFood.JobOnThing))]
    internal static class Patch_WorkGiver_Warden_DeliverFood
    {
        private static void Prefix() => REFoodRules.feedScope++;

        private static void Finalizer() => REFoodRules.feedScope--;

        private static void Postfix(WorkGiver_Warden_DeliverFood __instance, Pawn pawn, Thing t, ref Job __result)
            => __result = REFetch.ConvertJob(pawn, __result, TargetIndex.A, REDefOf.RWARE_FetchToInventory, __result?.count ?? 0, t, __instance.def);
    }

    [HarmonyPatch(typeof(WorkGiver_Warden_Feed), nameof(WorkGiver_Warden_Feed.JobOnThing))]
    internal static class Patch_WorkGiver_Warden_Feed
    {
        private static void Prefix() => REFoodRules.feedScope++;

        private static void Finalizer() => REFoodRules.feedScope--;

        private static void Postfix(WorkGiver_Warden_Feed __instance, Pawn pawn, Thing t, ref Job __result)
            => __result = REFetch.ConvertJob(pawn, __result, TargetIndex.A, REDefOf.RWARE_FetchToInventory, __result?.count ?? 0, t, __instance.def);
    }

    /// <summary>嬰兒食品：找食物和建立工作是兩個函式，後者不知道是誰要餵，所以記下來。</summary>
    [HarmonyPatch(typeof(ChildcareUtility))]
    internal static class Patch_ChildcareUtility
    {
        private static Pawn lastFeeder;

        [HarmonyPatch(nameof(ChildcareUtility.FindBabyFoodForBaby)), HarmonyPostfix]
        private static void Find(Pawn feeder, Pawn baby, ref Thing __result)
        {
            bool desperate = REFoodRules.Hungry(baby);
            __result = REFetch.ProxyIfBetter(feeder, __result, t => REFoodRules.CanEat(feeder, baby, t, desperate), t => REFoodRules.Score(baby, t), baby.PositionHeld, REFoodRules.Margin);
            if (__result != null && REFetch.IsDigital(__result))
                lastFeeder = feeder;
        }

        [HarmonyPatch(nameof(ChildcareUtility.MakeBottlefeedJob)), HarmonyPostfix]
        private static void Convert(Pawn baby, Thing foodSource, ref Job __result)
        {
            if (foodSource == null || !REFetch.IsDigital(foodSource))
                return;
            int count = FoodUtility.WillIngestStackCountOf(baby, foodSource.def, FoodUtility.GetNutrition(baby, foodSource, foodSource.def));
            __result = REFetch.ConvertJob(lastFeeder, __result, TargetIndex.B, REDefOf.RWARE_FetchToFeedBaby, count, baby);
        }
    }

    /// <summary>馴服、訓練動物用的食物。</summary>
    [HarmonyPatch(typeof(WorkGiver_InteractAnimal), "TakeFoodForAnimalInteractJob")]
    internal static class Patch_WorkGiver_InteractAnimal
    {
        private static void Prefix() => REFoodRules.animalScope++;

        private static void Finalizer() => REFoodRules.animalScope--;

        private static void Postfix(Pawn pawn, ref Job __result)
            => __result = REFetch.ConvertJob(pawn, __result, TargetIndex.A, REDefOf.RWARE_FetchToInventory, __result?.count ?? 0);
    }

    [HarmonyPatch(typeof(FoodUtility), nameof(FoodUtility.BestFoodSourceOnMap))]
    internal static class Patch_FoodUtility_BestFoodSourceOnMap
    {
        private static void Postfix(Pawn getter, Pawn eater, FoodPreferability maxPref, ref ThingDef foodDef, ref Thing __result)
        {
            if (REFoodRules.animalScope <= 0)
                return;
            Thing found = REFetch.ProxyIfBetter(getter, __result, t => REFoodRules.CanEat(getter, eater, t, false, maxPref),
                t => REFoodRules.Score(eater, t), eater.PositionHeld, REFoodRules.Margin);
            if (found == null || !REFetch.IsDigital(found))
                return;
            __result = found;
            foodDef = found.def;
        }
    }
}
