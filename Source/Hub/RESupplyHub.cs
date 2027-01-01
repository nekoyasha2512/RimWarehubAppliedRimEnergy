using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>供應中樞的設施元件：網路運作中才啟用，最多連 8 座工作台。</summary>
    public class CompRESupplyFacility : CompFacility
    {
        public const int MaxTables = 8;

        public override bool CanBeActive => parent.Spawned && parent.GetComp<CompRENode>().Online;

        public override bool CanLink() => LinkedBuildings.Count < MaxTables;

        public override string CompInspectStringExtra()
            => "RWARE_HubTables".Translate(LinkedBuildings.Count, MaxTables) + "\n" + base.CompInspectStringExtra();
    }

    public class Building_RESupplyHub : Building
    {
        private CompRENode node;
        private CompRESupplyFacility facility;

        public CompRENode Node => node ??= GetComp<CompRENode>();

        public CompRESupplyFacility Facility => facility ??= GetComp<CompRESupplyFacility>();

        public List<Building_WorkTable> Tables => Facility.LinkedBuildings.OfType<Building_WorkTable>().Where(t => t.Spawned).OrderBy(t => t.thingIDNumber).ToList();

        public override string GetInspectString()
        {
            var sb = new StringBuilder(base.GetInspectString());
            if (Spawned)
                sb.AppendInNewLine(Node.InspectLine());
            return sb.ToString();
        }
    }

    /// <summary>所有工作台都能連供應中樞，包含其他模組的，所以在 Def 載入後才加。</summary>
    [StaticConstructorOnStartup]
    internal static class REHubLinks
    {
        internal static readonly int linkedDefs;

        static REHubLinks()
        {
            ThingDef hub = REDefOf.RWARE_SupplyHub;
            if (hub == null)
                return;
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs)
            {
                if (!def.IsWorkTable || def.IsBlueprint || def.IsFrame)
                    continue;
                CompProperties_AffectedByFacilities props = def.GetCompProperties<CompProperties_AffectedByFacilities>();
                if (props == null)
                {
                    props = new CompProperties_AffectedByFacilities();
                    def.comps.Add(props);
                }
                props.linkableFacilities ??= new List<ThingDef>();
                if (!props.linkableFacilities.Contains(hub))
                    props.linkableFacilities.Add(hub);
                linkedDefs++;
            }
            hub.GetCompProperties<CompProperties_Facility>()?.ResolveReferences(hub);
        }
    }

    public static class RESupply
    {
        /// <summary>除錯計數，不存檔。</summary>
        public static int supplied;

        /// <summary>工作台連結的、運作中的供應中樞。</summary>
        public static Building_RESupplyHub HubOf(Thing table)
        {
            CompAffectedByFacilities links = table?.TryGetComp<CompAffectedByFacilities>();
            if (links == null || !table.Spawned)
                return null;
            foreach (Thing facility in links.LinkedFacilitiesListForReading)
            {
                if (facility is Building_RESupplyHub hub && hub.Spawned && hub.Node.Online)
                    return hub;
            }
            return null;
        }

        /// <summary>工作台有沒有連供應中樞，不管有沒有運作。</summary>
        public static bool Linked(Thing table)
            => table?.TryGetComp<CompAffectedByFacilities>()?.LinkedFacilitiesListForReading.Any(f => f is Building_RESupplyHub) ?? false;

        /// <summary>
        /// 工作真正開始時，把數位材料放到工作台上。回傳 false = 材料已經不夠，工作不能開始。
        /// 數位物品絕不能留在工作裡，否則原版會直接從儲存單元拿走。
        /// </summary>
        internal static bool Materialize(Pawn pawn, Job job)
        {
            if (job?.targetQueueB == null || job.countQueue == null || !job.targetQueueB.Any(t => REFetch.IsDigital(t.Thing)))
                return true;
            Thing table = job.targetA.Thing;
            Building_RESupplyHub hub = HubOf(table);
            if (hub == null || !pawn.CanReserve(table))
                return false;
            // 先確認每一份都還夠，才開始拿
            for (int i = 0; i < job.targetQueueB.Count; i++)
            {
                Thing thing = job.targetQueueB[i].Thing;
                if (REFetch.IsDigital(thing) && REFetch.Unreserved(thing, pawn) < job.countQueue[i])
                    return false;
            }
            for (int i = 0; i < job.targetQueueB.Count; i++)
            {
                Thing thing = job.targetQueueB[i].Thing;
                if (!REFetch.IsDigital(thing))
                    continue;
                Thing piece = CompREStorageUnit.Of(thing).TakeOut(thing, job.countQueue[i]);
                int count = piece.stackCount;
                Thing placed = PlaceOnTable(piece, table);
                if (placed == null)
                    return false;
                job.targetQueueB[i] = placed;
                job.countQueue[i] = Mathf.Min(count, placed.stackCount);
                supplied++;
            }
            return true;
        }

        private static Thing PlaceOnTable(Thing piece, Thing table)
        {
            Thing result = null;
            void Placed(Thing t, int _)
            {
                result = t;
                t.SetForbidden(false, false);
            }
            foreach (IntVec3 cell in ((IBillGiver)table).IngredientStackCells)
            {
                if (GenPlace.TryPlaceThing(piece, cell, table.Map, ThingPlaceMode.Direct, Placed))
                    return result;
            }
            return GenPlace.TryPlaceThing(piece, table.InteractionCell, table.Map, ThingPlaceMode.Near, Placed) ? result : null;
        }
    }

    /// <summary>找材料：先看數位的夠不夠（小人不用走），不夠時照原版，再不夠時兩邊合起來。</summary>
    [HarmonyPatch(typeof(WorkGiver_DoBill), "TryFindBestBillIngredients")]
    internal static class Patch_WorkGiver_DoBill_TryFindBestBillIngredients
    {
        private delegate bool InSet(List<Thing> available, Bill bill, List<ThingCount> chosen, IntVec3 rootCell, bool alreadySorted, List<IngredientCount> missing);

        private static readonly InSet inSet = AccessTools.MethodDelegate<InSet>(AccessTools.Method(typeof(WorkGiver_DoBill), "TryFindBestBillIngredientsInSet"));
        private static readonly Func<Thing, Bill, bool> usable = AccessTools.MethodDelegate<Func<Thing, Bill, bool>>(AccessTools.Method(typeof(WorkGiver_DoBill), "IsUsableIngredient"));

        private static void Postfix(Bill bill, Pawn pawn, Thing billGiver, List<ThingCount> chosen, List<IngredientCount> missingIngredients, ref bool __result)
        {
            if (!(billGiver is Building_WorkTable) || bill.recipe.ingredients.Count == 0 || pawn.Faction != Faction.OfPlayer)
                return;
            Building_RESupplyHub hub = RESupply.HubOf(billGiver);
            if (hub == null)
                return;
            List<Thing> digital = REDigital.DigitalThings(hub.Node.NetworkId).Where(t => usable(t, bill) && REFetch.Unreserved(t, pawn) == t.stackCount).ToList();
            if (digital.Count == 0)
                return;
            var picked = new List<ThingCount>();
            IntVec3 root = billGiver.def.hasInteractionCell ? billGiver.InteractionCell : billGiver.Position;
            bool found = inSet(digital.ToList(), bill, picked, root, false, null);
            if (!found && !__result)
            {
                float radius = bill.ingredientSearchRadius;
                List<Thing> all = pawn.Map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver).Where(t => t.Spawned && usable(t, bill) && !t.IsForbidden(pawn)
                    && (radius >= 999f || t.Position.InHorDistOf(billGiver.Position, radius)) && !t.Position.Fogged(t.Map)
                    && pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, pawn.NormalMaxDanger())).ToList();
                all.AddRange(digital);
                picked.Clear();
                found = inSet(all, bill, picked, root, false, null);
            }
            if (!found)
                return;
            chosen.Clear();
            chosen.AddRange(picked);
            missingIngredients?.Clear();
            __result = true;
        }
    }

    [HarmonyPatch(typeof(JobDriver_DoBill), nameof(JobDriver_DoBill.TryMakePreToilReservations))]
    internal static class Patch_JobDriver_DoBill_Materialize
    {
        [HarmonyPriority(Priority.High)]
        private static bool Prefix(JobDriver_DoBill __instance, ref bool __result)
        {
            if (RESupply.Materialize(__instance.pawn, __instance.job))
                return true;
            __result = false;
            return false;
        }
    }

    // ───────── 存放方式「直接存入網路」 ─────────

    /// <summary>
    /// 完工時原版先通知任務、再看產物清單：清單空了就直接結束。在這裡把產物存進網路並清空清單。
    /// 放不下的（或中樞已經不在）放在小人腳邊。
    /// </summary>
    [HarmonyPatch(typeof(QuestManager), nameof(QuestManager.Notify_ThingsProduced))]
    internal static class Patch_QuestManager_Notify_ThingsProduced
    {
        private static void Postfix(Pawn worker, List<Thing> things)
        {
            Job job = worker?.CurJob;
            if (job?.bill == null || !worker.Spawned || job.bill.GetStoreMode() != REDefOf.RWARE_StoreInNetwork)
                return;
            Building_RESupplyHub hub = RESupply.HubOf(job.targetA.Thing);
            foreach (Thing thing in things)
            {
                int count = thing.stackCount;
                int stored = hub == null ? 0 : REDigital.Deposit(hub.Node.NetworkId, thing, worker.Map, hub.Position);
                if (stored < count && !thing.Destroyed && !GenPlace.TryPlaceThing(thing, worker.Position, worker.Map, ThingPlaceMode.Near))
                    Log.Error(RimEnergyMod.LogPrefix + "Could not place " + thing + " near " + worker.Position + ".");
            }
            things.Clear();
        }
    }

    /// <summary>連結供應中樞的工作台才看得到「直接存入網路」。</summary>
    [HarmonyPatch(typeof(Dialog_BillConfig), nameof(Dialog_BillConfig.DoWindowContents))]
    internal static class Patch_Dialog_BillConfig
    {
        private static Bill current;
        internal static int replaced;

        private static void Prefix(Bill_Production ___bill) => current = ___bill;

        private static void Finalizer() => current = null;

        internal static bool Allowed(Bill bill)
            => bill is Bill_Production && !(bill is Bill_Autonomous) && RESupply.Linked(bill.billStack?.billGiver as Thing);

        private static IEnumerable<BillStoreModeDef> Modes()
            => DefDatabase<BillStoreModeDef>.AllDefs.Where(d => d != REDefOf.RWARE_StoreInNetwork || Allowed(current));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo from = AccessTools.PropertyGetter(typeof(DefDatabase<BillStoreModeDef>), nameof(DefDatabase<BillStoreModeDef>.AllDefs));
            MethodInfo to = AccessTools.Method(typeof(Patch_Dialog_BillConfig), nameof(Modes));
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(from))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = to;
                    replaced++;
                }
                yield return instruction;
            }
            if (replaced == 0)
                Log.Warning(RimEnergyMod.LogPrefix + "Could not find the store mode list in Dialog_BillConfig.");
        }
    }

    // ───────── 工作台分頁 ─────────

    /// <summary>供應中樞的「工作台」分頁：下拉選單選一座工作台，下面是它原本的工作列表。</summary>
    public class ITab_REHub : ITab
    {
        private static readonly Vector2 WinSize = new Vector2(420f, 520f);

        private Building_WorkTable selected;
        private Vector2 scroll;
        private float viewHeight = 1000f;
        private Bill mouseover;

        public ITab_REHub()
        {
            size = WinSize;
            labelKey = "RWARE_TabHub";
        }

        private Building_RESupplyHub Hub => SelThing as Building_RESupplyHub;

        public override bool IsVisible => Hub != null && Hub.Faction == Faction.OfPlayer;

        internal static string LabelFor(Building_WorkTable table) => "RWARE_HubTable".Translate(table.LabelCap, table.billStack.Count);

        protected override void FillTab()
        {
            List<Building_WorkTable> tables = Hub.Tables;
            Rect rect = new Rect(0f, 0f, WinSize.x, WinSize.y).ContractedBy(10f);
            if (tables.Count == 0)
            {
                Widgets.Label(new Rect(rect.x, rect.y + 20f, rect.width, 60f), "RWARE_HubNoTables".Translate());
                return;
            }
            if (selected == null || !tables.Contains(selected))
                selected = tables[0];
            var pick = new Rect(rect.x, rect.y + 16f, rect.width - 40f, 30f);
            if (Widgets.ButtonText(pick, LabelFor(selected)))
            {
                Find.WindowStack.Add(new FloatMenu(tables.Select(t => new FloatMenuOption(LabelFor(t), () => selected = t, t.def, null, false,
                    MenuOptionPriority.Default, _ => GenDraw.DrawArrowPointingAt(t.DrawPos))).ToList()));
            }
            DrawPaste(new Rect(rect.xMax - 28f, rect.y + 19f, 24f, 24f));
            var list = new Rect(rect.x, rect.y + 54f, rect.width, rect.height - 54f);
            mouseover = selected.billStack.DoListing(list, () => RecipeOptions(selected), ref scroll, ref viewHeight);
        }

        private void DrawPaste(Rect rect)
        {
            Bill copied = BillUtility.Clipboard;
            if (copied == null)
                return;
            bool possible = selected.def.AllRecipes.Contains(copied.recipe) && copied.recipe.AvailableNow && copied.recipe.AvailableOnNow(selected) && selected.billStack.Count < BillStack.MaxCount;
            TooltipHandler.TipRegion(rect, (possible ? "PasteBillTip" : "ClipboardBillNotAvailableHere").Translate() + ": " + copied.LabelCap);
            GUI.color = possible ? Color.white : Color.gray;
            if (Widgets.ButtonImageFitted(rect, REUnitsTabTex.Paste, GUI.color) && possible)
            {
                Bill bill = copied.Clone();
                bill.InitializeAfterClone();
                selected.billStack.AddBill(bill);
                SoundDefOf.Tick_Low.PlayOneShotOnCamera();
            }
            GUI.color = Color.white;
        }

        /// <summary>和原版工作台分頁一樣的配方選單。</summary>
        internal static List<FloatMenuOption> RecipeOptions(Building_WorkTable table)
        {
            var options = new List<FloatMenuOption>();
            foreach (RecipeDef recipe in table.def.AllRecipes)
            {
                if (!recipe.AvailableNow || !recipe.AvailableOnNow(table))
                    continue;
                Add(recipe, null);
                foreach (Ideo ideo in Faction.OfPlayer.ideos.AllIdeos)
                {
                    foreach (Precept_Building precept in ideo.cachedPossibleBuildings)
                    {
                        if (precept.ThingDef == recipe.ProducedThingDef)
                            Add(recipe, precept);
                    }
                }
            }
            if (options.Count == 0)
                options.Add(new FloatMenuOption("NoneBrackets".Translate(), null));
            return options;

            void Add(RecipeDef recipe, Precept_ThingStyle precept)
            {
                string label = precept != null ? "RecipeMake".Translate(precept.LabelCap).CapitalizeFirst() : recipe.LabelCap;
                options.Add(new FloatMenuOption(label, () =>
                {
                    if (!table.Map.mapPawns.FreeColonists.Any(p => recipe.PawnSatisfiesSkillRequirements(p)))
                        Bill.CreateNoPawnsWithSkillDialog(recipe);
                    table.billStack.AddBill(recipe.MakeNewBill(precept));
                }, recipe.UIIconThing, null, false, MenuOptionPriority.Default, null, null, 29f,
                    r => Widgets.InfoCardButton(r.x + 5f, r.y + (r.height - 24f) / 2f, recipe, precept), null, true, -recipe.displayPriority));
            }
        }

        public override void TabUpdate()
        {
            if (mouseover == null)
                return;
            if (selected != null && selected.Spawned)
                mouseover.TryDrawIngredientSearchRadiusOnMap(selected.Position);
            mouseover = null;
        }
    }
}
