using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub.AppliedRimEnergy.DevTest
{
    /// <summary>
    /// RIMENERGY_DEVTEST_DEMO：擺好展示場景，依序開各個畫面並截圖，最後停在地圖上讓人操作，不會自己關閉。
    /// </summary>
    public partial class RimEnergyDevTest
    {
        private static bool DemoOnly => !Environment.GetEnvironmentVariable("RIMENERGY_DEVTEST_DEMO").NullOrEmpty();

        private static int demoStep;
        private static int demoFrame;
        private static Building_REDriveArray sideArray;
        private static Building_RECrystalIncubator demoGrower;
        private static Building_REOutputBus demoOutput;
        private static Building demoTransmitter;

        private static void RunDemo()
        {
            if (LongEventHandler.AnyEventNowOrWaiting)
                return;
            if (demoStep == 0)
            {
                BuildDemo();
                demoStep = 1;
                return;
            }
            demoFrame++;
            if (demoFrame == 1)
            {
                CloseDemoWindows();
                Messages.Clear();
                if (!OpenDemoView(demoStep))
                {
                    finished = true;
                    CollectLog();
                    System.IO.File.WriteAllText(OutputPath, report + "\n" + string.Join("\n", logLines.Skip(logBeforeTest)) + "\nDEMO READY");
                }
            }
            else if (demoFrame == 60)
            {
                ScreenshotTaker.TakeNonSteamShot("re_demo" + demoStep);
            }
            else if (demoFrame >= 90)
            {
                demoFrame = 0;
                demoStep++;
            }
        }

        private static void CloseDemoWindows()
        {
            foreach (Window window in Find.WindowStack.Windows.Where(w => w is Dialog_WarehubContents || w is FloatMenu || w is Dialog_KeepCount).ToList())
                window.Close(false);
            Find.Selector.ClearSelection();
        }

        private static void SetGrid(bool on) => HarmonyLib.Traverse.Create(typeof(Dialog_WarehubContents)).Property("GridView").SetValue(on);

        private static void ShowTab(Thing thing, Type tab)
        {
            Find.Selector.Select(thing);
            Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Inspect, false);
            InspectPaneUtility.OpenTab(tab);
        }

        private static bool OpenDemoView(int step)
        {
            switch (step)
            {
                case 1:
                    break;
                case 2:
                    Find.Selector.Select(controller);
                    break;
                case 3:
                    ShowTab(array, typeof(ITab_REUnits));
                    break;
                case 4:
                    Find.Selector.Select(sideArray);
                    break;
                case 5:
                    SetGrid(true);
                    terminal.OpenUI();
                    break;
                case 6:
                    SetGrid(false);
                    terminal.OpenUI();
                    break;
                case 7:
                    ShowTab(demoOutput, typeof(ITab_REBusFilter));
                    break;
                case 8:
                    ShowTab(hub, typeof(ITab_REHub));
                    break;
                case 9:
                    Find.Selector.Select(bridge);
                    break;
                case 10:
                    Find.Selector.Select(demoGrower);
                    break;
                case 11:
                    Find.Selector.Select(demoTransmitter);
                    break;
                default:
                    SetGrid(true);
                    Find.CameraDriver.SetRootPosAndSize(At(20, 14).ToVector3Shifted(), 13f);
                    return false;
            }
            return true;
        }

        private static void StoreMany(params (string def, int count)[] items)
        {
            foreach ((string def, int count) in items)
            {
                ThingDef thingDef = Def(def);
                if (thingDef.stackLimit > 1)
                {
                    Store(thingDef, count);
                    continue;
                }
                for (int i = 0; i < count; i++)
                {
                    Thing thing = Make(thingDef);
                    thing.TryGetComp<CompQuality>()?.SetQuality((QualityCategory)(2 + i % 3), null);
                    StoreThing(thing);
                }
            }
        }

        private static void BuildDemo()
        {
            Setup();
            BoostTestPower();
            ClearArena();
            foreach (ResearchProjectDef project in DefDatabase<ResearchProjectDef>.AllDefs.Where(p => !p.IsFinished && (p.defName.StartsWith("RWARE_") || p.techLevel <= TechLevel.Spacer)).ToList())
                Find.ResearchManager.FinishProject(project, false, null, false);
            Ticks(500);
            ClearArena();
            // 房間
            var room = new CellRect(At(4, 5).x, At(4, 5).z, 34, 18);
            foreach (IntVec3 cell in room)
            {
                if (room.EdgeCells.Contains(cell) && cell != At(20, 5))
                    Build(ThingDefOf.Wall, cell, null, ThingDefOf.WoodLog);
                else
                    Map.terrainGrid.SetTerrain(cell, TerrainDefOf.WoodPlankFloor);
            }
            Build(ThingDefOf.Door, At(20, 5), null, ThingDefOf.WoodLog);

            Build(Def("VanometricPowerCell"), At(27, 12));
            controller = Build<Building_REController>("RWARE_Controller", At(24, 12));
            Cables(7, 23, 12);
            for (int z = 13; z <= 19; z++)
                Build(Def("RWARE_Cable"), At(14, z));
            Cables(15, 22, 16);
            Cables(8, 32, 11, "PowerConduit");
            for (int z = 12; z <= 17; z++)
                Build(ThingDefOf.PowerConduit, At(30, z));
            for (int x = 25; x <= 29; x++)
                Build(ThingDefOf.PowerConduit, At(x, 17));
            Cables(28, 28, 13, "PowerConduit");
            Cables(28, 28, 12, "PowerConduit");
            Build(Def("RWARE_Cable"), At(12, 11));
            Build(Def("RWARE_Cable"), At(12, 10));
            Build(ThingDefOf.PowerConduit, At(26, 12));
            Build(ThingDefOf.PowerConduit, At(25, 12));

            array = Build<Building_REDriveArray>("RWARE_DriveArray", At(17, 14));
            sideArray = Build<Building_REDriveArray>("RWARE_DriveArray", At(22, 14), Rot4.East);
            terminal = Build<Building_RETerminal>("RWARE_Terminal", At(9, 21), Rot4.North);
            PowerUp();
            foreach (string size in new[] { "8x", "16x", "32x", "64x", "128x", "256x" })
                array.TryInsert(Unit(size));
            PowerUp();
            StoreMany(("Steel", 520), ("WoodLog", 300), ("Plasteel", 180), ("ComponentIndustrial", 60), ("ComponentSpacer", 8), ("Gold", 120), ("Silver", 1500), ("Cloth", 240),
                ("MedicineIndustrial", 40), ("MealFine", 30), ("Beer", 45), ("RawPotatoes", 220), ("BlocksGranite", 260), ("Chemfuel", 150), ("Neutroamine", 60),
                ("Gun_AssaultRifle", 3), ("Gun_BoltActionRifle", 2), ("MeleeWeapon_LongSword", 2), ("Apparel_Parka", 3), ("Apparel_PowerArmor", 1),
                ("RWARE_RymtusFlawless", 45), ("RWARE_RymtusFlawed", 60), ("RWARE_RymtusEmbryo", 25));
            // 內容存好才插，燈號才有不同的樣子
            foreach (string size in new[] { "256x", "128x", "64x" })
                sideArray.TryInsert(Unit(size));

            // 牆掛面板：北牆
            var input = Build<Building_REInputBus>("RWARE_InputBus", At(11, 21), Rot4.North);
            demoOutput = Build<Building_REOutputBus>("RWARE_OutputBus", At(13, 21), Rot4.North);
            demoOutput.Filter.filter.SetAllow(ThingDefOf.Steel, true);
            demoOutput.Filter.filter.SetAllow(ThingDefOf.WoodLog, true);
            var storageBus = Build<Building_REStorageBus>("RWARE_StorageBus", At(16, 21), Rot4.North);
            foreach (IntVec3 cell in new[] { input.Position, demoOutput.Position, storageBus.Position })
                Build(Def("ShelfSmall"), cell);
            demoOutput.KeepCount = 50;
            Build<Building_RETerminal>("RWARE_Terminal", At(5, 14), Rot4.West);
            Build<Building_RETerminal>("RWARE_Terminal", At(12, 6), Rot4.South);

            hub = Build<Building_RESupplyHub>("RWARE_SupplyHub", At(20, 20));
            bench = Build<Building_WorkTable>("RWARE_ComponentBench", At(23, 20), Rot4.North);
            bridge = Build<Building_REQuantumBridge>("RWARE_QuantumBridge", At(7, 13), Rot4.North);
            Thing card = ThingMaker.MakeThing(REDefOf.RWARE_SyncCard);
            card.TryGetComp<CompRESyncCard>().linkId = GameComponent_RimEnergy.Instance.NewLinkId();
            bridge.TryInsert(card);
            // 另一段沒有控制器的線纜，靠第二座橋接過來
            Build(Def("VanometricPowerCell"), At(28, 14));
            var farBridge = Build<Building_REQuantumBridge>("RWARE_QuantumBridge", At(32, 13), Rot4.North);
            Thing pair = ThingMaker.MakeThing(REDefOf.RWARE_SyncCard);
            pair.TryGetComp<CompRESyncCard>().linkId = card.TryGetComp<CompRESyncCard>().linkId;
            farBridge.TryInsert(pair);
            Build(Def("RWARE_Cable"), At(34, 13));
            Build(Def("RWARE_Cable"), At(35, 13));
            Build<Building_RETerminal>("RWARE_Terminal", At(36, 14), Rot4.East);
            demoTransmitter = Build<Building>("RWARE_Transmitter", At(12, 18));

            demoGrower = Build<Building_RECrystalIncubator>("RWARE_CrystalIncubator", At(29, 19));
            demoGrower.Add(REDefOf.RWARE_RymtusEmbryo, 20);
            demoGrower.Progress = 0.65f;
            demoGrower.Catalyst.Refuel(8f);
            var second = Build<Building_RECrystalIncubator>("RWARE_CrystalIncubator", At(32, 19));
            second.Add(REDefOf.RWARE_RymtusEmbryo, 12);
            second.Progress = 0.2f;
            second.Catalyst.Refuel(3f);
            Build<Building_RECrystalIncubator>("RWARE_CrystalIncubator", At(35, 19));

            // 地上的物品
            string[] sizes = { "8x", "16x", "32x", "64x", "128x", "256x" };
            for (int i = 0; i < sizes.Length; i++)
                GenSpawn.Spawn(Unit(sizes[i]), At(7 + i, 9), Map).SetForbidden(false, false);
            (ThingDef def, int count)[] shown =
            {
                (REDefOf.RWARE_RymtusFlawed, 1), (REDefOf.RWARE_RymtusFlawed, 40), (REDefOf.RWARE_RymtusEmbryo, 1), (REDefOf.RWARE_RymtusEmbryo, 40), (REDefOf.RWARE_RymtusFlawless, 1),
                (REDefOf.RWARE_RymtusFlawless, 40), (REDefOf.RWARE_RymtusCore, 1), (REDefOf.RWARE_SyncCard, 1), (REDefOf.RWARE_WirelessTerminal, 1)
            };
            for (int i = 0; i < shown.Length; i++)
                Put(shown[i].def, Mathf.Min(shown[i].count, shown[i].def.stackLimit), At(22 + i, 8));

            foreach (IntVec3 cell in room)
                Map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
            foreach (int x in new[] { 11, 20, 34 })
                Build(Def("StandingLamp"), At(x, x == 34 ? 11 : 13));
            Map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
            At(20, 10).GetRoom(Map).Temperature = 8f;
            // 清晨的光會把顏色染橘，調到中午才看得準
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (36 - GenLocalDate.HourOfDay(Map)) % 24 * GenDate.TicksPerHour);
            int column = 0;
            foreach (Pawn pawn in Map.mapPawns.FreeColonistsSpawned.ToList())
            {
                Teleport(pawn, At(18 + column++ * 2, 7));
                pawn.drafter.Drafted = true;
            }
            PowerUp();
            Ticks(200);
            Check("控制器上線", controller.IsOnline);
            foreach (CompPowerTrader p in Map.listerBuildings.allBuildingsColonist.Select(b => b.GetComp<CompPowerTrader>()).Where(p => p != null))
                Check("有電 " + p.parent.def.defName + p.parent.Position, p.PowerOn);
            foreach (CompRENode node in Map.GetComponent<MapComponent_RENetwork>().Nodes)
                Check("連上網路 " + node.parent.def.defName + node.parent.Position, node.Online);
            Find.CameraDriver.SetRootPosAndSize(At(20, 14).ToVector3Shifted(), 11f);
            CollectLog();
            logBeforeTest = logLines.Count;
        }
    }
}
