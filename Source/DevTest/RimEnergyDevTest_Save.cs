using System.Collections.Generic;
using System.Linq;
using RimWarehub.API;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace RimWarehub.AppliedRimEnergy.DevTest
{
    public partial class RimEnergyDevTest
    {
        private static int savedNetwork;
        private static int savedLink;
        private static string savedUnitLabel;
        private static float savedProgress;

        private static void SetupSave()
        {
            foreach (Pawn pawn in Map.mapPawns.FreeColonistsSpawned.ToList())
            {
                ResetPawn(pawn);
                AllowWork(pawn);
            }
            BuildSite("16x", "64x");
            Store(ThingDefOf.Steel, 100);
            Store(Def("MealFine"), 7);
            Slot(1).Partition.Priority = StoragePriority.Low;
            Slot(1).Partition.filter.SetAllow(ThingDefOf.WoodLog, false);
            var output = WallPanel<Building_REOutputBus>("RWARE_OutputBus", 14, 9);
            output.KeepCount = 25;
            output.Filter.filter.SetAllow(ThingDefOf.Gold, true);
            var input = WallPanel<Building_REInputBus>("RWARE_InputBus", 12, 9);
            input.Filter.filter.SetAllow(ThingDefOf.Jade, false);
            terminal.SetAllowed(WarehubTerminalUsers.Animal, false);
            bridge = Build<Building_REQuantumBridge>("RWARE_QuantumBridge", At(6, 12), Rot4.North);
            bridge.TryInsert(ThingMaker.MakeThing(REDefOf.RWARE_SyncCard));
            bridge.Card.TryGetComp<CompRESyncCard>().linkId = GameComponent_RimEnergy.Instance.NewLinkId();
            Build<Building>("RWARE_Transmitter", At(12, 14));
            var incubator = Build<Building_RECrystalIncubator>("RWARE_CrystalIncubator", At(30, 30));
            incubator.AcceptFlawed = true;
            incubator.AcceptEmbryo = false;
            incubator.Add(REDefOf.RWARE_RymtusEmbryo, 7);
            incubator.Add(REDefOf.RWARE_RymtusFlawed, 4);
            incubator.Catalyst.Refuel(3f);
            incubator.Progress = savedProgress = 0.4f;
            bench = Build<Building_WorkTable>("RWARE_ComponentBench", At(16, 18));
            hub = Build<Building_RESupplyHub>("RWARE_SupplyHub", At(20, 17));
            PowerUp();
            AddBill("RWARE_MakeEmbryo_Flawed").SetStoreMode(REDefOf.RWARE_StoreInNetwork);
            worker.apparel.Wear((Apparel)Make(REDefOf.RWARE_WirelessTerminal));
            // 和玩家右鍵命令穿上一樣；服裝方案預設沒勾，不強制的話原版會自己脫掉
            worker.outfits.forcedHandler.SetForced((Apparel)REWireless.WornBy(worker).parent, true);
            REWireless.WornBy(worker).Bind(Net);
            savedNetwork = Net;
            savedLink = bridge.LinkId;
            savedUnitLabel = Slot(0).Tooltip;
        }

        private static T Find1<T>() where T : Building => Map.listerBuildings.allBuildingsColonist.OfType<T>().Single();

        /// <summary>正在取用時存檔：讀檔後工作要能接下去或正常結束。</summary>
        private static void StartFetchBeforeSave()
        {
            Teleport(patient, At(20, 9));
            REFetch.ClearCache();
            patient.needs.food.CurLevelPercentage = 0.1f;
            Job job = Give(Giver<JobGiver_GetFood>(), patient);
            Check("存檔前有人正在取用", REFetch.IsFetchJob(job), job);
            if (job != null)
                patient.jobs.StartJob(job, JobCondition.InterruptForced);
        }

        private static void VerifyLoaded()
        {
            Section("讀檔後");
            controller = Find1<Building_REController>();
            terminal = Find1<Building_RETerminal>();
            array = Find1<Building_REDriveArray>();
            bridge = Find1<Building_REQuantumBridge>();
            bench = Map.listerBuildings.allBuildingsColonist.OfType<Building_WorkTable>().First(b => b.def == REDefOf.RWARE_ComponentBench);
            hub = Find1<Building_RESupplyHub>();
            Check("控制器上線、網路編號不變", controller.IsOnline && controller.NetworkId == savedNetwork, controller.NetworkId);
            Check("終端在網路裡", terminal.HaulDestinationEnabled && terminal.NetworkId == savedNetwork);
            Check("終端使用者設定", !terminal.AllowsCategory(WarehubTerminalUsers.Animal) && terminal.AllowsCategory(WarehubTerminalUsers.Colonist));
            Check("單元與欄位", array.UnitCount == 2 && Slot(0).Fields == 16 && Slot(1).Fields == 64);
            Eq("單元說明相同", Slot(0).Tooltip, savedUnitLabel);
            Check("內容", Digital(ThingDefOf.Steel) == 100 && Digital(Def("MealFine")) == 7, Digital(ThingDefOf.Steel) + " / " + Digital(Def("MealFine")));
            Check("分區", Slot(1).Partition.Priority == StoragePriority.Low && !Slot(1).Partition.filter.Allows(ThingDefOf.WoodLog) && Slot(1).Partition.filter.Allows(ThingDefOf.Steel));
            Thing meal = REDigital.DigitalThings(Net).First(t => t.def.defName == "MealFine");
            float rot = meal.TryGetComp<CompRottable>().RotProgress;
            Ticks(300);
            Eq("讀檔後還是凍結", meal.TryGetComp<CompRottable>().RotProgress, rot);
            var output = Find1<Building_REOutputBus>();
            Check("輸出匯流排", output.KeepCount == 25 && output.Filter.filter.Allows(ThingDefOf.Gold) && !output.Filter.filter.Allows(ThingDefOf.Steel) && output.Working);
            var input = Find1<Building_REInputBus>();
            Check("輸入匯流排", !input.Filter.filter.Allows(ThingDefOf.Jade) && input.Filter.filter.Allows(ThingDefOf.Steel) && input.Working);
            Check("同步卡", bridge.LinkId == savedLink && savedLink > 0);
            Check("新的編號不重複", GameComponent_RimEnergy.Instance.NewLinkId() > savedLink);
            var incubator = Find1<Building_RECrystalIncubator>();
            Check("催生器", incubator.EmbryoCount == 7 && incubator.FlawedCount == 4 && incubator.AcceptFlawed && !incubator.AcceptEmbryo
                && UnityEngine.Mathf.Abs(incubator.Progress - savedProgress) < 0.001f && incubator.Catalyst.Fuel > 2.9f, incubator.Progress);
            Check("補給艙不會再送", GameComponent_RymtusPod.Instance.Sent);
            Check("中樞連結與存放方式", RESupply.HubOf(bench) == hub && ((Bill_Production)bench.billStack[0]).GetStoreMode() == REDefOf.RWARE_StoreInNetwork);
            worker = Map.mapPawns.FreeColonistsSpawned.First(p => REWireless.WornBy(p) != null);
            patient = Map.mapPawns.FreeColonistsSpawned.First(p => p != worker);
            Eq("無線終端的綁定", REWireless.WornBy(worker).BoundNetwork, savedNetwork);
            for (int i = 0; i < 40; i++)
                Ticks(60);
            Check("存檔時進行中的取用有結束", REFetch.ReservationCount == 0 || !REFetch.IsFetchJob(patient.CurJob), patient.CurJob);
        }

        // ───────── 第二張地圖：量子橋、發信器 ─────────

        private static Map MakeSecondMap(out IntVec3 center)
        {
            TileFinder.TryFindNewSiteTile(out PlanetTile tile);
            var parent = (MapParent)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.Settlement);
            parent.Tile = tile;
            parent.SetFaction(Faction.OfPlayer);
            Find.WorldObjects.Add(parent);
            CollectLog();
            int start = logLines.Count;
            Map second = MapGenerator.GenerateMap(new IntVec3(75, 1, 75), parent, MapGeneratorDefOf.Base_Player);
            CollectLog();
            for (int i = start; i < logLines.Count; i++)
                report.AppendLine("  （產生第二張地圖時的訊息）" + logLines[i].Split('\n')[0]);
            logLines.RemoveRange(start, logLines.Count - start);
            IntVec3 found = CellRect.WholeMap(second).ContractedBy(14).Cells.OrderBy(c => c.DistanceToSquared(second.Center))
                .First(c => CellRect.CenteredOn(c, 10).Cells.All(x => x.GetThingList(second).All(t => t.def.destroyable)));
            center = found;
            foreach (IntVec3 cell in CellRect.CenteredOn(found, 10))
            {
                foreach (Thing thing in cell.GetThingList(second).ToList())
                {
                    if (!thing.Destroyed)
                        thing.Destroy();
                }
                second.roofGrid.SetRoof(cell, null);
                second.terrainGrid.SetTerrain(cell, TerrainDefOf.Concrete);
            }
            return second;
        }

        private static T BuildOn<T>(Map map, string def, IntVec3 cell, Rot4? rot = null) where T : Thing
        {
            Thing thing = ThingMaker.MakeThing(Def(def), Def(def).MadeFromStuff ? ThingDefOf.Steel : null);
            thing.SetFactionDirect(Faction.OfPlayer);
            return (T)GenSpawn.Spawn(thing, cell, map, rot ?? (Def(def).rotatable ? Rot4.South : Rot4.North));
        }

        private static void TestSecondMap()
        {
            Section("量子橋");
            Map home = Map;
            Map second = MakeSecondMap(out IntVec3 c);
            IntVec3 P(int x, int z) => c + new IntVec3(x, 0, z);
            BuildOn<Building>(second, "VanometricPowerCell", P(6, 0));
            for (int x = -5; x <= 5; x++)
                BuildOn<Building>(second, "PowerConduit", P(x, 0));
            var otherBridge = BuildOn<Building_REQuantumBridge>(second, "RWARE_QuantumBridge", P(3, 0), Rot4.North);
            for (int x = -4; x <= 2; x++)
                BuildOn<Building>(second, "RWARE_Cable", P(x, 0));
            BuildOn<Building>(second, "Wall", P(-3, 5));
            var otherTerminal = BuildOn<Building_RETerminal>(second, "RWARE_Terminal", P(-3, 4), Rot4.North);
            var otherArray = BuildOn<Building_REDriveArray>(second, "RWARE_DriveArray", P(-1, 3));
            otherArray.TryInsert(Unit("8x"));
            PowerUp(second);
            PowerUp(home);
            Check("沒卡時另一邊離線", !otherTerminal.HaulDestinationEnabled && bridge.Partner == null);
            Thing card = ThingMaker.MakeThing(REDefOf.RWARE_SyncCard);
            card.TryGetComp<CompRESyncCard>().linkId = bridge.LinkId;
            otherBridge.TryInsert(card);
            Ticks(31);
            Check("兩座都有電", bridge.Powered && otherBridge.Powered);
            Check("同編號連線後上線", otherTerminal.HaulDestinationEnabled && otherTerminal.NetworkId == Net, otherTerminal.UnusableReason());
            Check("資訊欄顯示座標", otherBridge.LinkLine() == "RWARE_BridgeLinked".Translate(Building_REQuantumBridge.CoordsOf(home)).ToString(), otherBridge.LinkLine());
            Check("本體也知道涵蓋兩張地圖", RimWarehubAPI.NetworkMaps(Net).Contains(second));
            Ticks(61);
            Check("控制器代付另一邊的裝置", controller.DevicePower >= 100f + 80f + 15f + 100f + 80f + 15f, controller.DevicePower);
            Eq("在另一張地圖取出", otherTerminal.Extract(Key(ThingDefOf.Steel), 30, false), 30);
            Check("東西出現在另一張地圖", second.listerThings.ThingsOfDef(ThingDefOf.Steel).Any(t => t.stackCount == 30 && t.Position.DistanceTo(otherTerminal.Position) < 4f));
            Thing jade = Make(ThingDefOf.Jade, 9);
            REDigital.Deposit(Net, jade, second, otherTerminal.Position);
            Check("優先存到同地圖的陣列", otherArray.UnitAt(0).Contents.Any(t => t.def == ThingDefOf.Jade));
            Eq("回家裡取出", terminal.Extract(Key(ThingDefOf.Jade), 9, false), 9);

            var otherController = BuildOn<Building_REController>(second, "RWARE_Controller", P(-5, 0));
            PowerUp(second);
            Check("兩邊都有控制器時不接、各自運作", REBridges.Refused(bridge.LinkId) && controller.IsOnline && otherController.IsOnline && otherTerminal.NetworkId == otherController.NetworkId);
            otherController.Destroy();
            Check("拆掉後重新接上", otherTerminal.HaulDestinationEnabled && otherTerminal.NetworkId == Net);

            Section("發信器");
            REWireless.Reset();
            Check("量子橋涵蓋的地圖可以無線使用", RimWarehubAPI.NetworkMaps(Net).Contains(second));
            Check("有發信器可以跨地圖交易", REWireless.HasActiveTransmitter(controller) && RimWarehubAPI.CanTradeAcrossMaps(Net));
            var beacon = BuildOn<Building_OrbitalTradeBeacon>(second, "OrbitalTradeBeacon", P(-1, -2));
            beacon.GetComp<CompPowerTrader>().PowerOn = true;
            var ship = new TradeShip(DefDatabase<TraderKindDef>.GetNamed("Orbital_BulkGoods"));
            second.passingShipManager.AddShip(ship);
            TradeSession.SetupWith(ship, Negotiator(), false);
            bool HomeGoods() => TradeUtility.AllLaunchableThingsForTrade(second, ship).Any(t => CompREStorageUnit.Of(t)?.Array?.Map == home);
            Check("信標旁有網路裝置時可以賣家裡的數位物品", HomeGoods());
            otherBridge.EjectCard();
            Ticks(1);
            Check("拔卡後斷線", !otherTerminal.HaulDestinationEnabled && !RimWarehubAPI.NetworkMaps(Net).Contains(second));
            CompREWireless wireless = REWireless.WornBy(worker);
            worker.DeSpawn();
            GenSpawn.Spawn(worker, P(0, -3), second);
            REWireless.Reset();
            Check("在別的地圖有發信器就能用", REWireless.UnusableReason(worker, wireless) == null && REWireless.UsableNet(worker) == Net, REWireless.UnusableReason(worker, wireless));
            Building transmitter = home.listerBuildings.allBuildingsColonist.First(b => b.def.defName == "RWARE_Transmitter");
            transmitter.Destroy();
            REWireless.Reset();
            Check("沒有發信器就不能用", REWireless.UsableNet(worker) == 0 && REWireless.UnusableReason(worker, wireless) == "RWARE_WirelessNoSignal".Translate().ToString());

            otherBridge.TryInsert(otherBridge.Map.listerThings.ThingsOfDef(REDefOf.RWARE_SyncCard).First());
            Ticks(31);
            Check("重新接上", otherTerminal.NetworkId == Net);
            Check("沒有發信器不能跨地圖交易", !HomeGoods());
            TradeSession.Close();
            second.passingShipManager.RemoveShip(ship);
            worker.DeSpawn();
            GenSpawn.Spawn(worker, At(8, 9), home);
            Current.Game.CurrentMap = home;
            RealTime.moteList.allMotes.RemoveAll(m => m.Map == second);
            Current.Game.DeinitAndRemoveMap(second, false);
            Ticks(61);
            Check("移除地圖後家裡照常運作", controller.IsOnline && bridge.Partner == null && terminal.HaulDestinationEnabled && !RimWarehubAPI.NetworkMaps(Net).Contains(second));
        }
    }
}
