using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub.AppliedRimEnergy.DevTest
{
    public partial class RimEnergyDevTest
    {
        // ───────── 補給艙與研究 ─────────

        private static void TestPodAndResearch()
        {
            Section("補給艙");
            ClearArena();
            var project = REDefOf.RWARE_Research_AppliedRimEnergy;
            GameComponent_RymtusPod pod = GameComponent_RymtusPod.Instance;
            Check("研究完成前不送", !project.IsFinished && !pod.TrySend() && !pod.Sent);
            for (int i = 0; i < 20; i++)
            {
                List<Thing> contents = IncidentWorker_RymtusPod.Contents();
                int flawed = contents.Where(t => t.def == REDefOf.RWARE_RymtusFlawed).Sum(t => t.stackCount);
                int flawless = contents.Where(t => t.def == REDefOf.RWARE_RymtusFlawless).Sum(t => t.stackCount);
                int cost = REDefOf.RWARE_CrystalIncubator.costList.First(c => c.thingDef == REDefOf.RWARE_RymtusFlawless).count;
                if (contents.Count(t => t.def == REDefOf.RWARE_RymtusCore) != 1 || flawed < 10 || flawed > 30 || flawless < cost + 5 || flawless > cost + 20)
                    Check("補給艙內容", false, flawed + " / " + flawless);
            }
            int letters = Find.LetterStack.LettersListForReading.Count;
            Find.ResearchManager.FinishProject(project);
            Check("研究完成時送出", pod.Sent && Find.LetterStack.LettersListForReading.Count > letters);
            Ticks(400);
            Check("東西掉下來了", Map.listerThings.ThingsOfDef(REDefOf.RWARE_RymtusCore).Count == 1 && Map.listerThings.ThingsOfDef(REDefOf.RWARE_RymtusFlawless).Any(),
                Map.listerThings.ThingsOfDef(REDefOf.RWARE_RymtusCore).Count);
            Check("同一個存檔只送一次", !pod.TrySend());
            pod.ResetForTest();
            Ticks(61);
            Check("開局就研究好的會補送", pod.Sent);
            Ticks(400);
            Eq("第二艙", Map.listerThings.ThingsOfDef(REDefOf.RWARE_RymtusCore).Count, 2);
            foreach (string name in new[] { "RWARE_Research_DigitalHub", "RWARE_Research_QuantumLink", "RWARE_Research_MoreDisks" })
                Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(name));
            foreach (ThingDef def in new[] { REDefOf.RWARE_RymtusCore, REDefOf.RWARE_RymtusFlawed, REDefOf.RWARE_RymtusFlawless })
            {
                foreach (Thing thing in Map.listerThings.ThingsOfDef(def).ToList())
                    thing.Destroy();
            }
        }

        // ───────── 催生器 ─────────

        /// <summary>7×7 的房間（含牆），左下角在 (x,z)，有門。</summary>
        private static Room BuildRoom(int x, int z, float temperature)
        {
            CellRect rect = new CellRect(At(x, z).x, At(x, z).z, 7, 7);
            foreach (IntVec3 cell in rect.EdgeCells)
            {
                if (cell.GetEdifice(Map) == null)
                    Build(cell == At(x + 3, z) ? ThingDefOf.Door : ThingDefOf.Wall, cell);
            }
            foreach (IntVec3 cell in rect)
                Map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
            Map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
            Room room = At(x + 3, z + 3).GetRoom(Map);
            room.Temperature = temperature;
            return room;
        }

        private static void Unroof()
        {
            foreach (IntVec3 cell in arena)
                Map.roofGrid.SetRoof(cell, null);
        }

        private static void TestIncubator()
        {
            Section("催生器速度");
            foreach ((float temp, float speed) in new[] { (-30f, 2f), (-5f, 2f), (10f, 1f), (25f, 0.5f), (25.1f, 0f), (40f, 0f) })
                Eq(temp + "°C", Building_RECrystalIncubator.SpeedAt(temp), speed);
            Check("-5 到 10 之間漸變", Mathf.Approximately(Building_RECrystalIncubator.SpeedAt(2.5f), 1.5f));

            Section("催生器");
            ClearArena();
            Room room = BuildRoom(5, 5, 10f);
            Build(Def("VanometricPowerCell"), At(13, 7));
            var incubator = Build<Building_RECrystalIncubator>("RWARE_CrystalIncubator", At(8, 8));
            PowerUp();
            Check("預設收原胚、不收瑕疵", incubator.Accepts(REDefOf.RWARE_RymtusEmbryo) && !incubator.Accepts(REDefOf.RWARE_RymtusFlawed));
            Eq("一開始是空的", incubator.Evaluate(), REIncubatorState.Empty);
            Eq("最多 20 個", incubator.Add(REDefOf.RWARE_RymtusEmbryo, 30), 20);
            Check("滿了不收", !incubator.Accepts(REDefOf.RWARE_RymtusEmbryo));
            Eq("沒有中性胺", incubator.Evaluate(), REIncubatorState.NoCatalyst);
            Eq("中性胺上限", incubator.Catalyst.Props.fuelCapacity, 10f);
            incubator.Catalyst.Refuel(10f);
            room.Temperature = 10f;
            Eq("條件都有就生長", incubator.Evaluate(), REIncubatorState.Growing);
            incubator.Progress = 0f;
            incubator.Grow(Building_RECrystalIncubator.BaseGrowTicks / 2);
            Check("10°C 半個週期長一半", Mathf.Abs(incubator.Progress - 0.5f) < 0.01f, incubator.Progress);
            Check("2.5 天用掉 1/6 個中性胺", Mathf.Abs(incubator.Catalyst.Fuel - (10f - 2.5f / 15f)) < 0.01f, incubator.Catalyst.Fuel);
            float before = incubator.Progress;
            Ticks(120);
            Check("實際經過時間也會長", incubator.Progress > before && incubator.State == REIncubatorState.Growing, incubator.Progress + " " + incubator.State);
            room.Temperature = 30f;
            Eq("太熱暫停", incubator.Evaluate(), REIncubatorState.TooHot);
            Check("資訊欄說明", incubator.GetInspectString().Length > 0 && !incubator.GetInspectString().Contains("\n\n"), incubator.GetInspectString());
            room.Temperature = 10f;
            incubator.GetComp<CompPowerTrader>().PowerOn = false;
            before = incubator.Progress;
            incubator.Grow(1000);
            Check("沒電暫停，進度保留", incubator.State == REIncubatorState.NoPower && incubator.Progress == before);
            PowerUp();
            Map.roofGrid.SetRoof(At(8, 6), null);
            foreach (IntVec3 cell in room.Cells.ToList())
                Map.roofGrid.SetRoof(cell, null);
            Map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
            Eq("沒屋頂算室外", incubator.Evaluate(), REIncubatorState.Outdoors);

            Check("沒長好不能採收", incubator.Harvest().Count == 0 && incubator.Count == 20);
            incubator.Progress = 1f;
            Check("長好後不能再裝", incubator.Grown && incubator.Add(REDefOf.RWARE_RymtusEmbryo, 1) == 0);
            List<Thing> products = incubator.Harvest(true);
            Check("20 個換 20 個，加晶核", products.Count == 2 && products[0].def == REDefOf.RWARE_RymtusFlawless && products[0].stackCount == 20 && products[1].def == REDefOf.RWARE_RymtusCore);
            incubator.Add(REDefOf.RWARE_RymtusEmbryo, 10);
            incubator.Progress = 0.5f;
            incubator.Add(REDefOf.RWARE_RymtusFlawed, 10);
            Check("補料拖慢：10 個 50% 再加 10 個變 25%", Mathf.Abs(incubator.Progress - 0.25f) < 0.001f && incubator.FlawedCount == 10, incubator.Progress);
            incubator.AcceptFlawed = true;
            MinifiedThing minified = incubator.MakeMinified();
            Check("搬移時內容保留", incubator.Count == 20 && Mathf.Abs(incubator.Progress - 0.25f) < 0.001f);
            GenSpawn.Spawn(minified.InnerThing.SplitOff(1), At(8, 8), Map);
            Check("放回來還在", incubator.Spawned && incubator.EmbryoCount == 10 && incubator.FlawedCount == 10 && incubator.AcceptFlawed);
            incubator.Destroy(DestroyMode.Deconstruct);
            Check("拆除時原料掉出來", CountOnMap(REDefOf.RWARE_RymtusEmbryo) == 10 && CountOnMap(REDefOf.RWARE_RymtusFlawed) == 10,
                CountOnMap(REDefOf.RWARE_RymtusEmbryo) + " / " + CountOnMap(REDefOf.RWARE_RymtusFlawed));
            Unroof();
        }

        // ───────── 供應中樞 ─────────

        private static Building_WorkTable bench;
        private static Building_RESupplyHub hub;

        private static Bill_Production AddBill(string recipe)
        {
            var bill = (Bill_Production)DefDatabase<RecipeDef>.GetNamed(recipe).MakeNewBill();
            bill.repeatCount = 1;
            bench.billStack.AddBill(bill);
            return bill;
        }

        private static readonly System.Reflection.MethodInfo findIngredients = AccessTools.Method(typeof(WorkGiver_DoBill), "TryFindBestBillIngredients");

        private static bool FindIngredients(Bill bill, Pawn pawn, out List<ThingCount> chosen)
        {
            chosen = new List<ThingCount>();
            return (bool)findIngredients.Invoke(null, new object[] { bill, pawn, bench, chosen, new List<IngredientCount>() });
        }

        private static void TestHub()
        {
            Section("供應中樞");
            BuildSite("16x");
            bench = Build<Building_WorkTable>("RWARE_ComponentBench", At(16, 18));
            hub = Build<Building_RESupplyHub>("RWARE_SupplyHub", At(20, 17));
            PowerUp();
            Check("連到工作台", hub.Tables.Contains(bench) && RESupply.HubOf(bench) == hub);
            Building far = Build<Building_WorkTable>("RWARE_ComponentBench", At(35, 35));
            Check("範圍外連不到", !RESupply.Linked(far));
            Pawn pawn = Colonist();
            Teleport(pawn, At(15, 20));
            Bill_Production bill = AddBill("RWARE_MakeEmbryo_Flawed");
            Check("沒材料時找不到", !FindIngredients(bill, pawn, out _));
            Store(REDefOf.RWARE_RymtusFlawed, 3);
            Check("只有一部分材料時找不到", !FindIngredients(bill, pawn, out _));
            ThingDef blocks = Def("BlocksGranite");
            Thing loose = Put(blocks, 10, At(12, 20));
            Check("數位不夠時和地圖上的合起來", FindIngredients(bill, pawn, out List<ThingCount> mixed) && mixed.Any(t => t.Thing == loose) && mixed.Any(t => REFetch.IsDigital(t.Thing)));
            Store(blocks, 40);
            Check("數位夠時全部用數位", FindIngredients(bill, pawn, out List<ThingCount> all) && all.Count == 2 && all.All(t => REFetch.IsDigital(t.Thing)));
            controller.Power.PowerOn = false;
            Check("離線時不供應", RESupply.HubOf(bench) == null && FindIngredients(bill, pawn, out List<ThingCount> offline) == false && !offline.Any(t => REFetch.IsDigital(t.Thing)));
            PowerUp();
            Check("連結的才能選「直接存入網路」", Patch_Dialog_BillConfig.Allowed(bill));
            var farBill = (Bill_Production)DefDatabase<RecipeDef>.GetNamed("RWARE_MakeEmbryo_Flawed").MakeNewBill();
            ((Building_WorkTable)far).billStack.AddBill(farBill);
            Check("沒連結的不能選", !Patch_Dialog_BillConfig.Allowed(farBill));
            Check("分頁有配方選單", ITab_REHub.RecipeOptions(bench).Count >= 10, ITab_REHub.RecipeOptions(bench).Count);
            far.Destroy();

            Section("做到 X 個");
            // 計數和工作台種類無關，放在哪張工作台都一樣
            var knife = (Bill_Production)DefDatabase<RecipeDef>.AllDefs.First(r => r.ProducedThingDef?.defName == "MeleeWeapon_Knife" && r.products.Count == 1).MakeNewBill();
            bench.billStack.AddBill(knife);
            knife.repeatMode = BillRepeatModeDefOf.TargetCount;
            knife.targetCount = 2;
            int Count(Bill_Production b) => b.recipe.WorkerCounter.CountProducts(b);
            int none = Count(knife);
            for (int i = 0; i < 2; i++)
            {
                Thing made = Make(Def("MeleeWeapon_Knife"));
                made.TryGetComp<CompQuality>().SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
                StoreThing(made);
            }
            Eq("數位的武器有算到", Count(knife), none + 2);
            Check("數量夠了就不做", !knife.ShouldDoNow());
            knife.qualityRange = new QualityRange(QualityCategory.Good, QualityCategory.Legendary);
            Eq("品質不符的不算", Count(knife), 0);
            knife.qualityRange = QualityRange.All;
            controller.Power.PowerOn = false;
            Eq("離線時不算", Count(knife), none);
            PowerUp();
            bill.repeatMode = BillRepeatModeDefOf.TargetCount;
            int embryos = Count(bill);
            Store(REDefOf.RWARE_RymtusEmbryo, 7);
            Map.resourceCounter.UpdateResourceCounts();
            Eq("一般資源沒有重複算", Count(bill), embryos + 7);
            bill.repeatMode = BillRepeatModeDefOf.RepeatCount;
            knife.billStack.Delete(knife);

            Section("同步卡配方");
            RecipeDef recipe = DefDatabase<RecipeDef>.GetNamed("RWARE_MakeSyncCards");
            List<Thing> cards = GenRecipe.MakeRecipeProducts(recipe, pawn, new List<Thing>(), null, bench).ToList();
            List<Thing> next = GenRecipe.MakeRecipeProducts(recipe, pawn, new List<Thing>(), null, bench).ToList();
            int Id(Thing t) => t.TryGetComp<CompRESyncCard>().LinkId;
            Check("一次兩張、編號相同", cards.Count == 2 && cards.All(c => c.stackCount == 1) && Id(cards[0]) == Id(cards[1]) && Id(cards[0]) > 0);
            Check("每次編號不同", Id(next[0]) != Id(cards[0]));
            Check("名稱有編號", cards[0].LabelCap.Contains("#" + Id(cards[0])), cards[0].LabelCap);
            Check("不會疊在一起", !cards[0].CanStackWith(cards[1]));
        }
    }
}
