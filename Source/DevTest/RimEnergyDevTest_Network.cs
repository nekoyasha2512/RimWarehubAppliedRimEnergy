using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub.AppliedRimEnergy.DevTest
{
    public partial class RimEnergyDevTest
    {
        // ───────── 共用場地 ─────────

        private static Building_REController controller;
        private static Building_RETerminal terminal;
        private static Building_REDriveArray array;

        private static int Net => controller.NetworkId;

        /// <summary>凡諾曼電池加大到 10000 W，測試不用蓋一堆發電機。</summary>
        private static void BoostTestPower()
        {
            CompProperties_Power props = Def("VanometricPowerCell").GetCompProperties<CompProperties_Power>();
            typeof(CompProperties_Power).GetField("basePowerConsumption", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(props, -10000f);
        }

        /// <summary>原版一次只開一台，這裡把有接上電網的全部打開，之後由真正的電網維持。</summary>
        private static void PowerUp(Map map = null)
        {
            map ??= Map;
            Ticks(1);
            // 原版在畫面更新時才重建電網，這裡同一個畫格內連續跑，要自己呼叫
            map.powerNetManager.UpdatePowerNetsAndConnections_First();
            Ticks(1);
            foreach (Building building in map.listerBuildings.allBuildingsColonist.ToList())
            {
                CompPowerTrader power = building.GetComp<CompPowerTrader>();
                if (power != null && power.PowerNet != null && !power.PowerOn && FlickUtility.WantsToBeOn(building))
                    power.PowerOn = true;
            }
            Ticks(3);
            if (controller != null && controller.Spawned && !controller.Power.PowerOn)
            {
                report.AppendLine("    供電：控制器電網=" + controller.Power.PowerNet?.CurrentEnergyGainRate() + " 接到=" + controller.Power.connectParent?.parent + " 要開=" + FlickUtility.WantsToBeOn(controller) + " 磁爆=" + map.gameConditionManager.ElectricityDisabled(map));
                foreach (CompPowerTrader p in map.listerBuildings.allBuildingsColonist.Select(b => b.GetComp<CompPowerTrader>()).Where(p => p != null))
                    report.AppendLine("      " + p.parent + " " + p.parent.Position + " " + p.PowerOn + " " + p.PowerOutput + " 網=" + (p.PowerNet == null ? "無" : p.PowerNet.powerComps.Count.ToString()));
            }
        }

        private static void Cables(int fromX, int toX, int z, string def = "RWARE_Cable")
        {
            for (int x = fromX; x <= toX; x++)
                Build(Def(def), At(x, z));
        }

        /// <summary>
        /// 標準場地：控制器在 (24,12)，電源在 (27,12)，線纜往左到 x=8；終端掛在 (10,11) 的牆上，操作格 (10,10)；驅動陣列在 (18,14)。
        /// </summary>
        private static void BuildSite(params string[] unitSizes)
        {
            ClearArena();
            Build(Def("VanometricPowerCell"), At(27, 12));
            controller = Build<Building_REController>("RWARE_Controller", At(24, 12));
            Cables(8, 23, 12);
            Cables(8, 26, 12, "PowerConduit");
            Build(ThingDefOf.Wall, At(10, 11));
            terminal = Build<Building_RETerminal>("RWARE_Terminal", At(10, 10), Rot4.North);
            array = Build<Building_REDriveArray>("RWARE_DriveArray", At(18, 14));
            foreach (string size in unitSizes)
                array.TryInsert(Unit(size));
            PowerUp();
        }

        private static Thing Unit(string size) => ThingMaker.MakeThing(Def("RWARE_StorageUnit_" + size));

        private static T WallPanel<T>(string defName, int x, int z) where T : Building
        {
            if (At(x, z + 1).GetEdifice(Map) == null)
                Build(ThingDefOf.Wall, At(x, z + 1));
            return Build<T>(defName, At(x, z), Rot4.North);
        }

        private static int Digital(ThingDef def) => REDigital.DigitalThings(Net).Where(t => t.def == def).Sum(t => t.stackCount);

        private static int Store(ThingDef def, int count, ThingDef stuff = null)
        {
            int stored = 0;
            while (count > 0)
            {
                int piece = Mathf.Min(count, def.stackLimit);
                stored += StoreThing(Make(def, piece, stuff));
                count -= piece;
            }
            return stored;
        }

        private static int StoreThing(Thing thing)
        {
            int stored = REDigital.Deposit(Net, thing, Map, terminal.Position);
            if (!thing.Destroyed && thing.holdingOwner == null && !thing.Spawned)
                thing.Destroy();
            return stored;
        }

        private static WarehubEntryKey Key(ThingDef def) => new WarehubEntryKey(def);

        // ───────── 定義 ─────────

        private static void TestDefs()
        {
            Section("定義");
            // 不能旋轉的建築只有一張圖，從建築選單放下去一定要朝北，朝南會整張圖上下顛倒
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs.Where(d => d.category == ThingCategory.Building && d.defName.StartsWith("RWARE_") && d.BuildableByPlayer))
            {
                var designator = new Designator_Build(def);
                Rot4 rot = (Rot4)typeof(Designator_Place).GetField("placingRot", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(designator);
                if (!def.rotatable)
                    Eq("建築選單放置方向 " + def.defName, rot, Rot4.North);
                var blueprint = (Thing)ThingMaker.MakeThing(def.blueprintDef);
                Check("藍圖沒有顛倒 " + def.defName, def.rotatable || blueprint.Graphic.data == null || !blueprint.Graphic.ShouldDrawRotated || rot == Rot4.North);
            }
            var expected = new Dictionary<string, (float cost, string before)>
            {
                ["RWARE_Research_AppliedRimEnergy"] = (1500, "MultiAnalyzer"),
                ["RWARE_Research_DigitalHub"] = (3000, "RWARE_Research_AppliedRimEnergy"),
                ["RWARE_Research_QuantumLink"] = (4500, "RWARE_Research_DigitalHub"),
                ["RWARE_Research_MoreDisks"] = (3000, "RWARE_Research_DigitalHub")
            };
            foreach (KeyValuePair<string, (float cost, string before)> pair in expected)
            {
                var project = DefDatabase<ResearchProjectDef>.GetNamed(pair.Key);
                Check(pair.Key, project.baseCost == pair.Value.cost && project.prerequisites.Single().defName == pair.Value.before
                    && project.tab.defName == "RWARE_ResearchTab" && project.techLevel == TechLevel.Spacer && project.requiredResearchBuilding.defName == "HiTechResearchBench");
            }
            var draws = new Dictionary<string, float>
            {
                ["RWARE_Terminal"] = 100, ["RWARE_DriveArray"] = 80, ["RWARE_InputBus"] = 60, ["RWARE_OutputBus"] = 60, ["RWARE_StorageBus"] = 60,
                ["RWARE_SupplyHub"] = 300, ["RWARE_Transmitter"] = 800
            };
            foreach (KeyValuePair<string, float> pair in draws)
                Eq(pair.Key + " 耗電", Def(pair.Key).GetCompProperties<CompProperties_RENode>().powerDraw, pair.Value);
            foreach ((string name, float watts) in new[] { ("RWARE_Controller", 500f), ("RWARE_QuantumBridge", 3000f), ("RWARE_CrystalIncubator", 400f), ("RWARE_ComponentBench", 250f) })
                Eq(name + " 耗電", Def(name).GetCompProperties<CompProperties_Power>().PowerConsumption, watts);
            // 堆疊模組會在進遊戲後改上限，這裡等改回來
            Ticks(61);
            int[] sizes = { 8, 16, 32, 64, 128, 256 };
            float[] power = { 15, 25, 40, 60, 90, 130 };
            var prices = new List<string>();
            for (int i = 0; i < sizes.Length; i++)
            {
                ThingDef unit = Def("RWARE_StorageUnit_" + sizes[i] + "x");
                CompProperties_REStorageUnit props = unit.GetCompProperties<CompProperties_REStorageUnit>();
                Check(unit.defName, props.fields == sizes[i] && props.powerDraw == power[i] && unit.stackLimit == 1, props.fields + " / " + props.powerDraw + " / " + unit.stackLimit);
                prices.Add(unit.defName + " " + unit.BaseMarketValue.ToString("F0"));
            }
            report.AppendLine("  市價：" + prices.ToCommaList());

            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs.Where(d => d.defName.StartsWith("RWARE_") && !d.IsBlueprint && !d.IsFrame))
            {
                Check(def.defName + " 有名稱與說明", !def.label.NullOrEmpty() && !def.description.NullOrEmpty());
                Check(def.defName + " 有圖示與貼圖", def.uiIcon != null && def.uiIcon != BaseContent.BadTex && def.graphic != null
                    && def.graphic.MatAt(Rot4.North)?.mainTexture is Texture tex && tex != BaseContent.BadTex);
                if (def.category == ThingCategory.Building)
                    Check(def.defName + " 可以建造", def.designationCategory?.defName == "RimWarehub" && !def.researchPrerequisites.NullOrEmpty() && !def.costList.NullOrEmpty());
            }
            foreach (string name in new[] { "RWARE_MakeEmbryo_Flawed", "RWARE_MakeEmbryo_Neutroamine", "RWARE_MakeEmbryo_Chemfuel", "RWARE_MakeSyncCards" })
                Check(name + " 在元件工作台", REDefOf.RWARE_ComponentBench.AllRecipes.Any(r => r.defName == name));
            foreach (int size in sizes)
                Check(size + "x 可以製作", REDefOf.RWARE_ComponentBench.AllRecipes.Any(r => r.ProducedThingDef?.defName == "RWARE_StorageUnit_" + size + "x"));
            foreach (string trader in new[] { "Orbital_Exotic", "Caravan_Outlander_Exotic", "Orbital_BulkGoods", "Caravan_Outlander_BulkGoods" })
                Check(trader + " 會賣瑕疵晶體", DefDatabase<TraderKindDef>.GetNamed(trader).stockGenerators.Any(g => g.HandlesThingDef(REDefOf.RWARE_RymtusFlawed)));
            int tables = DefDatabase<ThingDef>.AllDefs.Count(d => d.IsWorkTable && !d.IsBlueprint && !d.IsFrame);
            Eq("所有工作台都能連供應中樞", REHubLinks.linkedDefs, tables);
            Check("製作單視窗的補丁有接上", CountReplaced() > 0);
            // 堆疊模組改了上限時改回來
            ThingDef small = Def("RWARE_StorageUnit_8x");
            small.stackLimit = 75;
            Ticks(61);
            Eq("儲存單元的堆疊上限會改回 1", small.stackLimit, 1);
        }

        private static int CountReplaced() => Patch_Dialog_BillConfig.replaced;

        // ───────── 線纜網路 ─────────

        private static bool CanPlace(string def, IntVec3 cell, Rot4? rot = null)
            => GenConstruct.CanPlaceBlueprintAt(Def(def), cell, rot ?? Rot4.North, Map).Accepted;

        private static void TestNetwork()
        {
            Section("線纜網路");
            ClearArena();
            controller = Build<Building_REController>("RWARE_Controller", At(24, 12));
            Cables(8, 23, 12);
            Build(ThingDefOf.Wall, At(10, 11));
            terminal = Build<Building_RETerminal>("RWARE_Terminal", At(10, 10), Rot4.North);
            Ticks(3);
            Check("沒電時離線", !controller.IsOnline && !terminal.HaulDestinationEnabled && terminal.UnusableReason() != null, terminal.UnusableReason());
            Building cell = Build<Building>("VanometricPowerCell", At(27, 12));
            PowerUp();
            Check("有電時上線", controller.IsOnline && terminal.HaulDestinationEnabled && terminal.UnusableReason() == null, terminal.UnusableReason());
            Eq("終端在控制器的網路", terminal.NetworkId, controller.NetworkId);
            Ticks(61);
            Eq("控制器代付終端的電", controller.Power.PowerOutput, -600f);
            array = Build<Building_REDriveArray>("RWARE_DriveArray", At(18, 14));
            array.TryInsert(Unit("8x"));
            array.TryInsert(Unit("256x"));
            Ticks(61);
            Eq("加上驅動陣列與單元", controller.Power.PowerOutput, -(600f + 80f + 15f + 130f));

            // 6 格範圍
            Building near = Build<Building>("RWARE_SupplyHub", At(14, 18));
            Building far = Build<Building>("RWARE_Transmitter", At(14, 19));
            Ticks(1);
            Check("6 格內連得上", near.GetComp<CompRENode>().Online);
            Check("7 格連不上", !far.GetComp<CompRENode>().Online && far.GetComp<CompRENode>().Circuit == null);
            Check("連不上時說明原因", far.GetInspectString().Contains("RWARE_NoController".Translate()), far.GetInspectString());
            near.Destroy();
            far.Destroy();

            // 斷線
            Thing cut = At(15, 12).GetThingList(Map).First(t => t.def.defName == "RWARE_Cable");
            cut.Destroy();
            Check("線纜斷掉後終端離線", !terminal.HaulDestinationEnabled && terminal.NetworkId == 0);
            Check("控制器這側不受影響", controller.IsOnline && array.Node.Online);
            Build(Def("RWARE_HiddenCable"), At(15, 12));
            Check("用藏線纜接回來", terminal.HaulDestinationEnabled && terminal.NetworkId == controller.NetworkId);

            // 兩座控制器
            var second = Build<Building_REController>("RWARE_Controller", At(12, 13));
            Ticks(3);
            Check("兩座控制器衝突", controller.Circuit.Conflict && !controller.IsOnline && !terminal.HaulDestinationEnabled);
            Check("資訊欄說明衝突", controller.GetInspectString().Contains("RWARE_NetworkConflict".Translate()), controller.GetInspectString());
            Eq("衝突時不代付裝置的電", controller.DevicePower, 0f);
            second.Destroy();
            Check("拆掉一座就恢復", controller.IsOnline && terminal.HaulDestinationEnabled);

            // 本體的連結功能不能改 RE 終端
            var plain = Build<Building_WarehubController>("RimWarehub_Controller", At(30, 30));
            Building_WarehubStorage cabinet = Build<Building_WarehubStorage>("RimWarehub_GeneralCabinet", At(33, 30));
            Eq("連結全部不把 RE 終端算進數量", plain.LinkAllUnlinkedOnMap(), 1);
            ((IWarehubNetworkMember)terminal).NetworkId = plain.NetworkId;
            Eq("本體連結不能改 RE 終端", terminal.NetworkId, controller.NetworkId);
            Check("RE 終端沒有連結按鈕", !terminal.GetGizmos().Any(g => g is Command_WarehubGrouped));
            Eq("本體櫃子連到本體控制器", cabinet.NetworkId, plain.NetworkId);
            plain.Destroy();

            // 沒電
            cell.Destroy();
            Ticks(3);
            Check("斷電後離線", !controller.IsOnline && !terminal.HaulDestinationEnabled);

            Section("放置規則");
            ClearArena();
            Build(ThingDefOf.PowerConduit, At(5, 5));
            Check("線纜可以和電線同格", CanPlace("RWARE_Cable", At(5, 5)));
            Build(ThingDefOf.Wall, At(6, 5));
            Check("線纜可以放在牆下", CanPlace("RWARE_Cable", At(6, 5)));
            Build(Def("RWARE_Cable"), At(7, 5));
            Check("同一格不能再放線纜", !CanPlace("RWARE_Cable", At(7, 5)));
            Check("可以換成藏線纜", CanPlace("RWARE_HiddenCable", At(7, 5)));
            Build(Def("RWARE_Controller"), At(9, 5));
            Check("控制器下面不用線纜", !CanPlace("RWARE_Cable", At(9, 5)));
            Check("終端要掛牆", !CanPlace("RWARE_Terminal", At(12, 12)));
            Check("終端可以掛牆", CanPlace("RWARE_Terminal", At(6, 4)));
            Check("匯流排可以掛牆", CanPlace("RWARE_InputBus", At(6, 4)) && CanPlace("RWARE_OutputBus", At(6, 4)) && CanPlace("RWARE_StorageBus", At(6, 4)));
            var old = Build<Building_WarehubTerminal>("RimWarehub_Terminal", At(6, 4), Rot4.North);
            Check("RE 終端可以覆蓋本體終端", CanPlace("RWARE_Terminal", At(6, 4)) && GenConstruct.CanReplace(Def("RWARE_Terminal"), old.def));
            Check("匯流排不能覆蓋終端", !CanPlace("RWARE_InputBus", At(6, 4)));
            Build(Def("RimWarehub_Controller"), At(12, 5));
            Check("RE 控制器可以覆蓋本體控制器", CanPlace("RWARE_Controller", At(12, 5)));
        }
    }
}
