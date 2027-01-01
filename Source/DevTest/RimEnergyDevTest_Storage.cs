using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RimWarehub.AppliedRimEnergy.DevTest
{
    public partial class RimEnergyDevTest
    {
        private static CompREStorageUnit Slot(int slot) => array.UnitAt(slot);

        private static Thing Digital1() => REDigital.DigitalThings(Net).First(t => t.def == ThingDefOf.Steel);

        private static void TestUnits()
        {
            Section("儲存單元");
            BuildSite("8x");
            CompREStorageUnit unit = Slot(0);
            Check("預設優先度是偏好、不收儲存單元", unit.Partition.Priority == StoragePriority.Preferred && !unit.Partition.filter.Allows(Def("RWARE_StorageUnit_8x")));
            Eq("存 700 鋼鐵只放得下 8 疊", Store(ThingDefOf.Steel, 700), 600);
            Eq("8 欄都用掉", unit.UsedFields, 8);
            Check("滿了不收", !REDigital.CanDeposit(Net, Make(ThingDefOf.WoodLog), Map, terminal.Position) && !terminal.Accepts(Put(ThingDefOf.WoodLog, 5, At(9, 9))));
            Eq("終端取出 100", terminal.Extract(Key(ThingDefOf.Steel), 100, true), 100);
            Eq("剩下 500", Digital(ThingDefOf.Steel), 500);
            Eq("地上 100", CountOnMap(ThingDefOf.Steel), 100);
            Check("取出後設為禁止", Map.listerThings.ThingsOfDef(ThingDefOf.Steel).Where(t => arena.Contains(t.Position)).All(t => t.IsForbidden(Faction.OfPlayer)));
            Eq("要求超過存量", terminal.Extract(Key(ThingDefOf.Steel), 9999, false), 500);
            Check("取完是空的", unit.Empty && Digital(ThingDefOf.Steel) == 0);

            // 補滿未滿的那疊再用新欄位
            Store(ThingDefOf.Steel, 50);
            Store(ThingDefOf.Steel, 50);
            Check("先補滿再開新欄", unit.UsedFields == 2 && unit.Contents.Any(t => t.stackCount == 75));
            // 不同耐久與品質分開放
            Thing knife = Make(Def("MeleeWeapon_Knife"), 1, ThingDefOf.Steel);
            knife.TryGetComp<CompQuality>().SetQuality(QualityCategory.Legendary, ArtGenerationContext.Colony);
            knife.HitPoints = 13;
            StoreThing(knife);
            var placed = new List<Thing>();
            Eq("取出指定品質的武器", terminal.Extract(new WarehubEntryKey(knife.def, ThingDefOf.Steel, (int)QualityCategory.Legendary), 1, false, placed), 1);
            Check("品質與耐久保留", placed.Count == 1 && placed[0].HitPoints == 13 && placed[0].TryGetQuality(out QualityCategory q) && q == QualityCategory.Legendary);

            Section("分區");
            BuildSite("16x", "16x");
            Slot(0).Partition.filter.SetDisallowAll();
            Slot(0).Partition.filter.SetAllow(ThingDefOf.Steel, true);
            Slot(1).Partition.filter.SetAllow(ThingDefOf.Steel, false);
            Store(ThingDefOf.Steel, 75);
            Store(ThingDefOf.WoodLog, 75);
            Check("各自進允許的單元", Slot(0).Contents.Single().def == ThingDefOf.Steel && Slot(1).Contents.Single().def == ThingDefOf.WoodLog);
            Slot(1).Partition.filter.SetAllow(ThingDefOf.Steel, true);
            Slot(1).Partition.Priority = StoragePriority.Critical;
            Store(ThingDefOf.Steel, 10);
            Check("優先度高的先放", Slot(1).Contents.Any(t => t.def == ThingDefOf.Steel && t.stackCount == 10));
            CompREStorageUnit moved = Slot(1);
            Check("取下單元", array.TryEject(moved) && array.UnitCount == 1 && moved.parent.Spawned);
            Check("取下後內容留在單元", moved.UsedFields == 2 && moved.Partition.Priority == StoragePriority.Critical && Digital(ThingDefOf.WoodLog) == 0);
            array.TryInsert(moved.parent);
            Eq("插回去又能用", Digital(ThingDefOf.WoodLog), 75);
            for (int i = array.UnitCount; i < Building_REDriveArray.SlotCount; i++)
                array.TryInsert(Unit("8x"));
            Check("8 個就滿了", !array.HasFreeSlot && !array.TryInsert(Unit("8x")));

            Section("種類上限");
            BuildSite("128x");
            int stored = 0;
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs.Where(d => d.category == ThingCategory.Item && !d.MadeFromStuff && d.EverStorable(false) && !d.IsCorpse && !d.HasComp(typeof(CompQuality))
                && !d.HasComp(typeof(CompREStorageUnit)) && d.thingClass == typeof(ThingWithComps) && Slot(0).Partition.filter.Allows(d)).Take(80))
                stored += Store(def, 1);
            Eq("種類最多 63", stored, CompREStorageUnit.MaxKinds);
            Eq("KindCount", Slot(0).KindCount, 63);
            ThingDef held = Slot(0).Contents[0].def;
            Eq("已有的種類還能放", Store(held, held.stackLimit), held.stackLimit);

            Section("凍結與統計");
            BuildSite("16x");
            Thing meal = Make(Def("MealFine"), 5);
            meal.TryGetComp<CompRottable>().RotProgress = 1000f;
            StoreThing(meal);
            Store(ThingDefOf.Steel, 75);
            Ticks(600);
            Thing frozen = REDigital.DigitalThings(Net).First(t => t.def.defName == "MealFine");
            Eq("數位儲存裡不會腐爛", frozen.TryGetComp<CompRottable>().RotProgress, 1000f);
            Map.resourceCounter.UpdateResourceCounts();
            int withDigital = Map.resourceCounter.GetCount(ThingDefOf.Steel);
            controller.Power.PowerOn = false;
            Map.resourceCounter.UpdateResourceCounts();
            Eq("計入資源，離線時不計", withDigital - Map.resourceCounter.GetCount(ThingDefOf.Steel), 75);
            Check("離線時不能存取", Store(ThingDefOf.WoodLog, 5) == 0 && terminal.Extract(Key(ThingDefOf.Steel), 5, false) == 0);
            PowerUp();
            Eq("復電後可以取", terminal.Extract(Key(ThingDefOf.Steel), 5, false), 5);

            Section("裝著東西的單元");
            Thing full = Slot(0).parent;
            Thing empty = Unit("16x");
            var ship = new TradeShip(DefDatabase<TraderKindDef>.GetNamed("Orbital_Exotic"));
            Check("不能賣", !TradeUtility.PlayerSellableNow(full, ship));
            RecipeDef upgrade = REDefOf.RWARE_ComponentBench.AllRecipes.First(r => r.ProducedThingDef?.defName == "RWARE_StorageUnit_32x");
            Bill bill = upgrade.MakeNewBill();
            Check("不能當升級材料", bill.IsFixedOrAllowedIngredient(empty) && !bill.IsFixedOrAllowedIngredient(full), upgrade.ingredients.Select(i => i.ToString()).ToCommaList());
            Check("不能放進另一個單元", !REDigital.CanDigitize(empty));
            array.Destroy(DestroyMode.KillFinalize);
            Check("陣列被摧毀時單元掉出來、內容還在", full.Spawned && !full.Destroyed && full.TryGetComp<CompREStorageUnit>().Contents.Any(t => t.def == ThingDefOf.Steel && t.stackCount == 70));
            Eq("網路裡沒有了", Digital(ThingDefOf.Steel), 0);
            array = null;
        }

        // ───────── 和本體櫃子、儲存匯流排一起 ─────────

        private static void TestDepositOrder()
        {
            Section("存入順序");
            BuildSite("8x");
            Building_WarehubStorage cabinet = Build<Building_WarehubStorage>("RimWarehub_GeneralCabinet", At(30, 20));
            cabinet.NetworkId = Net;
            Check("本體櫃子可以連 RE 控制器", controller.IsOnline && WarehubNetworkManager.Instance.StoragesOf(Net).Contains(cabinet));
            cabinet.GetStoreSettings().Priority = StoragePriority.Preferred;
            var shelf = Build<Building_Storage>("Shelf", At(30, 25));
            shelf.GetStoreSettings().Priority = StoragePriority.Preferred;
            shelf.GetStoreSettings().filter.SetAllowAll(null);
            var bus = WallPanel<Building_REStorageBus>("RWARE_StorageBus", 14, 9);
            bus.Destroy();
            // 1 單元未滿 → 2 櫃子未滿 → 3 單元空欄 → 4 櫃子空格
            Put(ThingDefOf.Steel, 70, cabinet.Position);
            Store(ThingDefOf.Steel, 5);
            // 櫃子有未滿的、單元沒有：先補櫃子
            Eq("先補櫃子未滿的", Held(cabinet, ThingDefOf.Steel), 75);
            Eq("單元還是空的", Digital(ThingDefOf.Steel), 0);
            Store(ThingDefOf.Steel, 30);
            Eq("再用單元的空欄位", Digital(ThingDefOf.Steel), 30);
            Store(ThingDefOf.Steel, 45);
            Eq("單元未滿的優先", Digital(ThingDefOf.Steel), 75);
            Store(ThingDefOf.WoodLog, 75 * 7);
            Eq("單元放滿 8 欄", Slot(0).UsedFields, 8);
            Store(ThingDefOf.Plasteel, 20);
            Eq("最後才用櫃子空格", Held(cabinet, ThingDefOf.Plasteel), 20);
            Slot(0).Partition.Priority = StoragePriority.Critical;
            Slot(0).Contents.First(t => t.def == ThingDefOf.WoodLog).Destroy();
            Store(ThingDefOf.Plasteel, 20);
            Eq("優先度高的單元勝過櫃子未滿的", Digital(ThingDefOf.Plasteel), 20);

            Section("取出順序");
            var got = new List<Thing>();
            Eq("從終端取塑鋼 25", terminal.Extract(Key(ThingDefOf.Plasteel), 25, false, got), 25);
            Check("本體櫃子的先取", Held(cabinet, ThingDefOf.Plasteel) == 0 && Digital(ThingDefOf.Plasteel) == 15, Held(cabinet, ThingDefOf.Plasteel) + " / " + Digital(ThingDefOf.Plasteel));

            Section("內容視窗");
            IWarehubItemSource source = new RENetworkItemSource(Net);
            Check("列出櫃子與數位", source.Things.Any(t => t.def == ThingDefOf.Steel && t.Spawned) && source.Things.Any(t => t.def == ThingDefOf.WoodLog && REFetch.IsDigital(t)));
            Eq("沒有重複", source.Things.Count(), source.Things.Distinct().Count());
            Check("容量合計", source.Capacity.total == cabinet.TotalCapacity + 8, source.Capacity);
            Check("控制器資訊欄有欄位用量", controller.GetInspectString().Contains("RWARE_DigitalUsage".Translate(Slot(0).UsedFields, 8)), controller.GetInspectString());
        }

        // ───────── 匯流排 ─────────

        private static void TestBuses()
        {
            Section("輸入匯流排");
            BuildSite("8x");
            var input = WallPanel<Building_REInputBus>("RWARE_InputBus", 14, 9);
            PowerUp();
            Check("運作中", input.Working);
            // 有人先預約要搬就不會吸，先徵召起來免得搶走
            List<Pawn> idle = Map.mapPawns.FreeColonistsSpawned.Where(p => p.drafter != null && !p.Drafted).ToList();
            idle.ForEach(p => p.drafter.Drafted = true);
            Put(ThingDefOf.Steel, 60, input.Position);
            Ticks(61);
            idle.ForEach(p => p.drafter.Drafted = false);
            Eq("自動吸進網路", Digital(ThingDefOf.Steel), 60);
            Thing wood = Put(ThingDefOf.WoodLog, 20, input.Position);
            wood.SetForbidden(true, false);
            input.WorkNow();
            Check("禁止的不吸", wood.Spawned && wood.stackCount == 20);
            wood.SetForbidden(false, false);
            input.Filter.filter.SetAllow(ThingDefOf.WoodLog, false);
            input.WorkNow();
            Check("沒勾選的不吸", wood.Spawned && wood.stackCount == 20);
            input.Filter.filter.SetAllow(ThingDefOf.WoodLog, true);
            Pawn pawn = Colonist();
            Job job = JobMaker.MakeJob(JobDefOf.Wait, wood);
            Map.reservationManager.Reserve(pawn, job, wood);
            input.WorkNow();
            Check("有人正要搬的不吸", wood.Spawned);
            Map.reservationManager.Release(wood, pawn, job);
            input.WorkNow();
            Eq("放開後就吸", Digital(ThingDefOf.WoodLog), 20);
            Thing unit = Unit("8x");
            GenSpawn.Spawn(unit, input.Position, Map);
            unit.SetForbidden(false, false);
            input.WorkNow();
            Check("儲存單元不吸", unit.Spawned);
            unit.Destroy();
            Slot(0).Partition.filter.SetDisallowAll();
            Thing gold = Put(ThingDefOf.Gold, 5, input.Position);
            input.WorkNow();
            Check("放不下時留在原地並顯示", gold.Spawned && input.NetworkFull && input.GetInspectString().Contains("RWARE_NetworkFull".Translate()));
            gold.Destroy();
            input.WorkNow();
            Check("沒東西時不再顯示滿", !input.NetworkFull);

            Section("輸出匯流排");
            BuildSite("8x");
            Store(ThingDefOf.Steel, 200);
            Store(ThingDefOf.WoodLog, 75);
            var output = WallPanel<Building_REOutputBus>("RWARE_OutputBus", 14, 9);
            PowerUp();
            output.KeepCount = 30;
            output.WorkNow();
            Eq("預設什麼都沒勾，不輸出", output.Position.GetThingList(Map).Count(t => t.def.category == ThingCategory.Item), 0);
            output.Filter.filter.SetAllow(ThingDefOf.Steel, true);
            output.KeepCount = 0;
            output.WorkNow();
            Check("數量 0 不輸出", output.Position.GetFirstItem(Map) == null);
            output.KeepCount = 30;
            Ticks(61);
            Thing pile = output.Position.GetFirstItem(Map);
            Check("輸出 30 個、不禁止", pile?.def == ThingDefOf.Steel && pile.stackCount == 30 && !pile.IsForbidden(Faction.OfPlayer), pile);
            Eq("網路少 30", Digital(ThingDefOf.Steel), 170);
            Ticks(120);
            Eq("夠了就不再輸出", CountOnMap(ThingDefOf.Steel), 30);
            Check("終端不收回輸出格的東西", !terminal.Accepts(pile));
            pile.SplitOff(12).Destroy();
            Ticks(61);
            Eq("少了會補", output.Position.GetFirstItem(Map).stackCount, 30);
            var limited = Build<Building_Storage>("ShelfSmall", output.Position);
            limited.GetStoreSettings().filter.SetAllowAll(null);
            limited.GetStoreSettings().Priority = StoragePriority.Normal;
            output.Position.GetFirstItem(Map)?.Destroy();
            Building_WarehubStorage rival = Cabinet("GeneralCabinet", At(30, 30));
            rival.NetworkId = Net;
            rival.GetStoreSettings().filter.SetAllowAll(null);
            rival.GetStoreSettings().Priority = StoragePriority.Critical;
            output.WorkNow();
            Check("有優先度更高的櫃子會收回去時不輸出", output.Position.GetFirstItem(Map) == null && output.GetInspectString().ToLowerInvariant().Contains(ThingDefOf.Steel.label.ToLowerInvariant()), "格上=" + output.Position.GetThingList(Map).ToStringSafeEnumerable() + " 櫃收=" + rival.Accepts(Digital1()) + " " + output.GetInspectString());
            rival.GetStoreSettings().filter.SetAllow(ThingDefOf.Steel, false);
            output.WorkNow();
            Check("櫃子不收這種物品時照常輸出", output.Position.GetFirstItem(Map)?.def == ThingDefOf.Steel && !output.GetInspectString().Contains("RWARE_OutputHeldBack".Translate("").ToString().Trim()), "格上=" + output.Position.GetThingList(Map).ToStringSafeEnumerable() + " 櫃收=" + rival.Accepts(Digital1()) + " " + output.GetInspectString());
            output.Position.GetFirstItem(Map)?.Destroy();
            rival.GetStoreSettings().filter.SetAllow(ThingDefOf.Steel, true);
            rival.GetStoreSettings().Priority = StoragePriority.Normal;
            output.WorkNow();
            Check("優先度一樣時照常輸出", output.Position.GetFirstItem(Map)?.def == ThingDefOf.Steel);
            rival.Destroy();
            limited.GetStoreSettings().filter.SetDisallowAll();
            output.Position.GetFirstItem(Map)?.Destroy();
            output.WorkNow();
            Check("架子不收時不輸出", output.Position.GetFirstItem(Map) == null);

            Section("儲存匯流排");
            BuildSite("8x");
            var shelf = Build<Building_Storage>("ShelfSmall", At(14, 9));
            shelf.GetStoreSettings().filter.SetAllowAll(null);
            shelf.GetStoreSettings().Priority = StoragePriority.Low;
            var storageBus = WallPanel<Building_REStorageBus>("RWARE_StorageBus", 14, 9);
            PowerUp();
            Check("找到架子", storageBus.Target == shelf, storageBus.Target);
            Thing jade = Put(ThingDefOf.Jade, 40, At(14, 9));
            Check("架上的東西在網路裡", REDigital.AllThings(Net).Contains(jade) && REDigital.InNetworkContainer(Net, jade));
            Check("終端不收已經在網路裡的", !terminal.Accepts(jade));
            Eq("經由終端取出", terminal.Extract(Key(ThingDefOf.Jade), 15, false), 15);
            Eq("架上剩 25", jade.stackCount, 25);
            Slot(0).Partition.filter.SetDisallowAll();
            Eq("單元不收時存到架子", Store(ThingDefOf.Uranium, 30), 30);
            Check("放在架上", At(14, 9).GetThingList(Map).Any(t => t.def == ThingDefOf.Uranium && t.stackCount == 30));
            shelf.GetStoreSettings().filter.SetDisallowAll();
            Eq("架子也不收時放不進去", Store(ThingDefOf.Gold, 5), 0);
            var pull = Build<Building_REInputBus>("RWARE_InputBus", At(14, 9), Rot4.East);
            Slot(0).Partition.filter.SetAllowAll(null);
            pull.WorkNow();
            Check("輸入匯流排不抽已接的架子", jade.Spawned && jade.stackCount == 25);
            pull.Destroy();
            storageBus.Destroy();
            Check("拆掉匯流排後不在網路裡", !REDigital.AllThings(Net).Contains(jade));
            Check("不能接的對象", !Building_REStorageBus.IsValidTarget(terminal) && !Building_REStorageBus.IsValidTarget(array) && !Building_REStorageBus.IsValidTarget(Build<Building>("RimWarehub_GeneralCabinet", At(33, 33))));
        }

        // ───────── 軌道交易 ─────────

        private static void TestTrade()
        {
            Section("軌道交易");
            BuildSite("16x");
            var beacon = Build<Building_OrbitalTradeBeacon>("OrbitalTradeBeacon", At(24, 15));
            beacon.GetComp<CompPowerTrader>().PowerOn = true;
            Store(ThingDefOf.Gold, 30);
            Store(ThingDefOf.Silver, 400);
            foreach (Thing silver in Map.listerThings.ThingsOfDef(ThingDefOf.Silver).ToList())
                silver.Destroy();
            Put(ThingDefOf.Silver, 100, At(25, 16));
            var ship = new TradeShip(DefDatabase<TraderKindDef>.GetNamed("Orbital_BulkGoods"));
            Map.passingShipManager.AddShip(ship);
            TradeSession.SetupWith(ship, Negotiator(), false);
            List<Thing> all = TradeUtility.AllLaunchableThingsForTrade(Map, ship).ToList();
            Check("數位物品可以交易", all.Any(t => t.def == ThingDefOf.Gold && REFetch.IsDigital(t)));
            Eq("沒有重複", all.Count, all.Distinct().Count());
            TradeUtility.LaunchThingsOfType(ThingDefOf.Silver, 250, Map, ship);
            Check("付款先用信標旁的，不夠的從數位補", CountOnMap(ThingDefOf.Silver) == 0 && Digital(ThingDefOf.Silver) == 250, CountOnMap(ThingDefOf.Silver) + " / " + Digital(ThingDefOf.Silver));
            Thing gold = REDigital.DigitalThings(Net).First(t => t.def == ThingDefOf.Gold);
            ship.GiveSoldThingToTrader(gold, 10, Colonist());
            Check("賣出 10 個", Digital(ThingDefOf.Gold) == 20 && ship.Goods.Where(t => t.def == ThingDefOf.Gold).Sum(t => t.stackCount) >= 10);
            Check("軌道商船：在交易視窗賣出數位物品", Deal(ThingDefOf.Gold, -5));
            Check("實際成交：數位的黃金少 5", Digital(ThingDefOf.Gold) == 15);
            controller.Power.PowerOn = false;
            Check("離線時不能交易", !TradeUtility.AllLaunchableThingsForTrade(Map, ship).Any(REFetch.IsDigital));
            PowerUp();
            beacon.Destroy();
            Build<Building_OrbitalTradeBeacon>("OrbitalTradeBeacon", At(38, 38)).GetComp<CompPowerTrader>().PowerOn = true;
            Check("控制器不在信標範圍時不能交易", !TradeUtility.AllLaunchableThingsForTrade(Map, ship).Any(REFetch.IsDigital));
            TradeSession.Close();
            Map.passingShipManager.RemoveShip(ship);
        }

        /// <summary>能談生意的殖民者；隨機開局沒有的話就生一個。</summary>
        private static Pawn Negotiator()
        {
            Pawn pawn = Map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p => !StatDefOf.TradePriceImprovement.Worker.IsDisabledFor(p));
            if (pawn == null)
            {
                pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, mustBeCapableOfViolence: true, validatorPostGear: p => !p.WorkTagIsDisabled(WorkTags.Social)));
                GenSpawn.Spawn(pawn, At(20, 32), Map);
            }
            return pawn;
        }

        /// <summary>用交易視窗的資料實際買賣（正 = 買、負 = 賣）。</summary>
        private static bool Deal(ThingDef def, int count)
        {
            Tradeable row = TradeSession.deal.AllTradeables.FirstOrDefault(t => t.HasAnyThing && t.ThingDef == def);
            if (row == null || !row.CanAdjustTo(count).Accepted)
            {
                report.AppendLine("    交易：" + def + " 列=" + (row != null) + " 我方=" + row?.CountHeldBy(Transactor.Colony) + " 對方=" + row?.CountHeldBy(Transactor.Trader));
                return false;
            }
            row.AdjustTo(count);
            TradeSession.deal.UpdateCurrencyCount();
            return TradeSession.deal.TryExecute(out bool traded) && traded;
        }

        private static void TestVisitorTrade()
        {
            Section("走路來的商隊");
            BuildSite("32x");
            foreach (Thing silver in Map.listerThings.ThingsOfDef(ThingDefOf.Silver).ToList())
                silver.Destroy();
            Store(ThingDefOf.Steel, 100);
            Store(ThingDefOf.Silver, 900);
            Faction faction = Find.FactionManager.AllFactionsVisible.First(f => !f.IsPlayer && !f.HostileTo(Faction.OfPlayer) && f.def.caravanTraderKinds.Any(k => k.defName.Contains("BulkGoods")));
            var parms = new IncidentParms { target = Map, faction = faction, traderKind = faction.def.caravanTraderKinds.First(k => k.defName.Contains("BulkGoods")), forced = true };
            Check("商隊來了", IncidentDefOf.TraderCaravanArrival.Worker.TryExecute(parms));
            Pawn trader = Map.mapPawns.AllPawnsSpawned.First(p => p.Faction == faction && p.trader?.traderKind != null);
            List<Pawn> party = trader.GetLord().ownedPawns.ToList();
            Teleport(trader, At(20, 30));
            Pawn seller = Negotiator();
            TradeSession.SetupWith(trader, seller, false);
            Tradeable steel = TradeSession.deal.AllTradeables.FirstOrDefault(t => t.HasAnyThing && t.ThingDef == ThingDefOf.Steel);
            Check("視窗列出數位物品", steel?.CountHeldBy(Transactor.Colony) >= 100, steel?.CountHeldBy(Transactor.Colony));
            Eq("視窗的銀算到數位", TradeSession.deal.CurrencyTradeable.CountHeldBy(Transactor.Colony), 900);
            int stock = trader.trader.Goods.Where(t => t.def == ThingDefOf.Steel).Sum(t => t.stackCount);
            Check("賣出 40 個鋼", Deal(ThingDefOf.Steel, -40));
            Check("數位少 40、商人多 40", Digital(ThingDefOf.Steel) == 60 && trader.trader.Goods.Where(t => t.def == ThingDefOf.Steel).Sum(t => t.stackCount) == stock + 40, Digital(ThingDefOf.Steel));
            TradeSession.SetupWith(trader, seller, false);
            Tradeable buy = TradeSession.deal.AllTradeables.First(t => t.HasAnyThing && !t.IsCurrency && !(t.AnyThing is Pawn) && t.TraderWillTrade && t.CountHeldBy(Transactor.Trader) > 0 && t.GetPriceFor(TradeAction.PlayerBuys) < 200f);
            int silverBefore = Digital(ThingDefOf.Silver);
            Check("買東西", Deal(buy.ThingDef, 1), buy.ThingDef);
            Check("從數位的銀付款", Digital(ThingDefOf.Silver) < silverBefore, Digital(ThingDefOf.Silver) + " / " + silverBefore);

            bool Sees() => trader.trader.ColonyThingsWillingToBuy(seller).Any(REFetch.IsDigital);
            Check("走得到時可以交易", Sees());
            controller.Power.PowerOn = false;
            Check("離線時不行", !Sees());
            PowerUp();
            foreach (IntVec3 cell in GenAdj.CellsAdjacent8Way(new TargetInfo(trader.Position, Map)))
                Build(ThingDefOf.Wall, cell);
            Map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
            Check("走不到終端和陣列時不行", !Sees());
            TradeSession.Close();
            foreach (Pawn pawn in party.Where(p => !p.Destroyed))
                RemovePawn(pawn);
            ClearArena();
        }
    }
}
