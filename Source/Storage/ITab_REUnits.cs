using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimWarehub.AppliedRimEnergy
{
    [StaticConstructorOnStartup]
    internal static class REUnitsTabTex
    {
        internal static readonly Texture2D Copy = ContentFinder<Texture2D>.Get("UI/Buttons/Copy");
        internal static readonly Texture2D Paste = ContentFinder<Texture2D>.Get("UI/Buttons/Paste");
    }

    /// <summary>驅動陣列的「儲存單元」分頁：上半 8 欄單元，下半是選到的單元的分區。</summary>
    public class ITab_REUnits : ITab
    {
        private const float ColumnWidth = 92f;
        private const float ColumnHeight = 168f;

        private readonly ThingFilterUI.UIState filterState = new ThingFilterUI.UIState();
        private int selectedSlot;
        private Building_REDriveArray lastArray;

        public ITab_REUnits()
        {
            size = new Vector2(Building_REDriveArray.SlotCount * ColumnWidth + 20f, 600f);
            labelKey = "RWARE_TabUnits";
        }

        private Building_REDriveArray Array => SelThing as Building_REDriveArray;

        internal int SelectedSlot
        {
            get => selectedSlot;
            set => selectedSlot = Mathf.Clamp(value, 0, Building_REDriveArray.SlotCount - 1);
        }

        public override bool IsVisible => Array != null && Array.Faction == Faction.OfPlayer;

        public override void OnOpen()
        {
            base.OnOpen();
            filterState.quickSearch.Reset();
        }

        public override void Notify_ClickOutsideWindow()
        {
            base.Notify_ClickOutsideWindow();
            filterState.quickSearch.Unfocus();
        }

        protected override void FillTab()
        {
            Building_REDriveArray array = Array;
            if (array == null)
                return;
            if (array != lastArray)
            {
                lastArray = array;
                selectedSlot = 0;
            }
            Rect rect = new Rect(0f, 0f, size.x, size.y).ContractedBy(10f);
            for (int i = 0; i < Building_REDriveArray.SlotCount; i++)
                DrawColumn(new Rect(rect.x + i * ColumnWidth, rect.y + 16f, ColumnWidth - 4f, ColumnHeight), array, i);
            var lower = new Rect(rect.x, rect.y + 16f + ColumnHeight + 10f, rect.width, rect.height - 26f - ColumnHeight);
            CompREStorageUnit unit = array.UnitAt(selectedSlot);
            if (unit == null)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(lower, "RWARE_SlotEmptyHint".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }
            DrawPartition(lower, unit);
        }

        private void DrawColumn(Rect rect, Building_REDriveArray array, int slot)
        {
            CompREStorageUnit unit = array.UnitAt(slot);
            Widgets.DrawMenuSection(rect);
            if (slot == selectedSlot)
                Widgets.DrawHighlightSelected(rect);
            else if (Mouse.IsOver(rect))
                Widgets.DrawHighlight(rect);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.UpperCenter;
            Widgets.Label(new Rect(rect.x, rect.y + 2f, rect.width, 18f), (slot + 1).ToStringCached());
            if (unit == null)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(rect, "RWARE_SlotEmpty".Translate());
                GUI.color = Color.white;
                ResetText();
                if (Widgets.ButtonInvisible(rect))
                    selectedSlot = slot;
                return;
            }
            Widgets.ThingIcon(new Rect(rect.center.x - 20f, rect.y + 20f, 40f, 40f), unit.parent);
            var name = new Rect(rect.x + 2f, rect.y + 62f, rect.width - 4f, 40f);
            Widgets.Label(name, unit.parent.def.LabelCap);
            ResetText();
            TooltipHandler.TipRegion(name, () => unit.Tooltip, unit.parent.thingIDNumber);

            float y = rect.y + 104f;
            var copy = new Rect(rect.center.x - 26f, y, 24f, 24f);
            TooltipHandler.TipRegionByKey(copy, "RWARE_CopyPartition");
            if (Widgets.ButtonImage(copy, REUnitsTabTex.Copy))
            {
                StorageSettingsClipboard.Copy(unit.Partition);
                SoundDefOf.Tick_High.PlayOneShotOnCamera();
                return;
            }
            if (StorageSettingsClipboard.HasCopiedSettings)
            {
                var paste = new Rect(rect.center.x + 2f, y, 24f, 24f);
                TooltipHandler.TipRegionByKey(paste, "RWARE_PastePartition");
                if (Widgets.ButtonImage(paste, REUnitsTabTex.Paste))
                {
                    StorageSettingsClipboard.PasteInto(unit.Partition);
                    SoundDefOf.Tick_Low.PlayOneShotOnCamera();
                    return;
                }
            }
            if (Widgets.ButtonText(new Rect(rect.x + 6f, rect.yMax - 32f, rect.width - 12f, 26f), "RWARE_Eject".Translate()))
            {
                array.TryEject(unit);
                return;
            }
            if (Widgets.ButtonInvisible(rect))
            {
                selectedSlot = slot;
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            }
        }

        private static void ResetText()
        {
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawPartition(Rect rect, CompREStorageUnit unit)
        {
            StorageSettings settings = unit.Partition;
            Widgets.Label(new Rect(rect.x, rect.y + 4f, rect.width - 200f, 26f), "RWARE_PartitionOf".Translate(selectedSlot + 1, unit.parent.def.LabelCap));
            if (Widgets.ButtonText(new Rect(rect.xMax - 180f, rect.y, 180f, 29f), "Priority".Translate() + ": " + settings.Priority.Label().CapitalizeFirst()))
            {
                var options = new List<FloatMenuOption>();
                foreach (StoragePriority value in Enum.GetValues(typeof(StoragePriority)))
                {
                    StoragePriority priority = value;
                    if (priority != StoragePriority.Unstored)
                        options.Add(new FloatMenuOption(priority.Label().CapitalizeFirst(), () => settings.Priority = priority));
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }
            ThingFilterUI.DoThingFilterConfigWindow(new Rect(rect.x, rect.y + 34f, rect.width, rect.height - 34f), filterState,
                settings.filter, unit.GetParentStoreSettings().filter, 8);
        }
    }
}
