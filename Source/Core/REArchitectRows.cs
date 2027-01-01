using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>看不見的補位：建築分頁裡讓 RE 的建築從新的一排開始。</summary>
    public class Designator_RERowBreak : Designator
    {
        public Designator_RERowBreak(float order)
        {
            Order = order;
        }

        public override AcceptanceReport CanDesignateCell(IntVec3 loc) => false;

        public override float GetWidth(float maxWidth) => Height;

        public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms) => new GizmoResult(GizmoState.Clear);

        public override bool GroupsWith(Gizmo other) => false;
    }

    /// <summary>原版由下往上排，RE 的建築順序在最後，補滿本體的最後一排後就會在上面。</summary>
    [HarmonyPatch]
    internal static class REArchitectRows
    {
        private const string Category = "RimWarehub";
        private const float DefaultStartX = 210f;
        /// <summary>和原版按鈕之間的間隔一樣。</summary>
        private const float Spacing = 5f;
        private static bool drawing;
        private static float startX = DefaultStartX;

        [HarmonyPatch(typeof(ArchitectCategoryTab), nameof(ArchitectCategoryTab.DesignationTabOnGUI)), HarmonyPrefix]
        private static void Before(ArchitectCategoryTab __instance) => drawing = __instance.def?.defName == Category;

        [HarmonyPatch(typeof(ArchitectCategoryTab), nameof(ArchitectCategoryTab.DesignationTabOnGUI)), HarmonyFinalizer]
        private static void After() => drawing = false;

        [HarmonyPatch(typeof(GizmoGridDrawer), nameof(GizmoGridDrawer.DrawGizmoGrid)), HarmonyPrefix]
        private static void Grid(float startX)
        {
            if (drawing)
                REArchitectRows.startX = startX;
        }

        [HarmonyPatch(typeof(DesignationCategoryDef), nameof(DesignationCategoryDef.ResolvedAllowedDesignators), MethodType.Getter), HarmonyPostfix]
        private static void Pad(ref IEnumerable<Designator> __result)
        {
            if (drawing)
                __result = WithBreak(__result.ToList(), startX, UI.screenWidth - 147);
        }

        private static bool IsRE(Designator designator)
            => designator is Designator_Place place && place.PlacingDef?.defName?.StartsWith("RWARE_", StringComparison.Ordinal) == true;

        internal static List<Designator> WithBreak(List<Designator> designators, float from, float limit)
        {
            List<Designator> visible = designators.Where(d => d.Visible).OrderBy(d => d.Order).ToList();
            int first = visible.FindIndex(IsRE);
            if (first <= 0)
                return designators;
            float maxWidth = limit - from;
            float x = from;
            for (int i = 0; i < first; i++)
            {
                float width = visible[i].GetWidth(maxWidth);
                if (x + width > limit)
                    x = from;
                x += width + Spacing;
            }
            var result = new List<Designator>(designators);
            float order = visible[first].Order - 0.5f;
            for (int guard = 0; guard < 60 && x + visible[first].GetWidth(maxWidth) <= limit; guard++)
            {
                result.Add(new Designator_RERowBreak(order));
                x += Gizmo.Height + Spacing;
            }
            return result;
        }
    }
}
