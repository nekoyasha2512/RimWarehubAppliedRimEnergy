using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RimWarehub.AppliedRimEnergy.DevTest
{
    public partial class RimEnergyDevTest
    {
        private class PawnCase
        {
            public string name;
            /// <summary>準備場地並回傳要做的工作；自己會去做的回傳 null，並把 auto 設為 true。</summary>
            public Func<Job> setup;
            public JobDef expected;
            public Func<bool> done;
            public Action after;
            public bool auto;
            /// <summary>經由終端取用的次數，-1 = 不檢查。</summary>
            public int fetches = 1;
            public int maxTicks = 4000;
            /// <summary>失敗時多記的現場資訊。</summary>
            public Func<string> detail;
        }

        private static List<PawnCase> cases;
        private static int caseIndex;
        private static int fetchedBefore;
        private static bool keepHappy = true;
        private static Pawn worker;
        private static Pawn patient;

        private static T Giver<T>() where T : ThinkNode_JobGiver, new() => new T();

        private static Job Give(ThinkNode_JobGiver giver, Pawn pawn)
        {
            giver.ResolveReferences();
            return (Job)AccessTools.Method(giver.GetType(), "TryGiveJob").Invoke(giver, new object[] { pawn });
        }

        private static Job Scan(string workGiver, Pawn pawn, Thing target)
        {
            var def = DefDatabase<WorkGiverDef>.GetNamed(workGiver);
            var scanner = (WorkGiver_Scanner)def.Worker;
            if (!scanner.HasJobOnThing(pawn, target))
                return null;
            Job job = scanner.JobOnThing(pawn, target);
            if (job != null)
                job.workGiverDef = def;
            return job;
        }

        private static void ResetPawn(Pawn pawn)
        {
            pawn.jobs.StopAll();
            pawn.jobs.jobQueue.Clear(pawn, true);
            pawn.carryTracker.innerContainer.ClearAndDestroyContents();
            pawn.inventory.innerContainer.ClearAndDestroyContents();
            pawn.inventory.UnloadEverything = false;
            Map.reservationManager.ReleaseAllClaimedBy(pawn);
        }

        private static void BeginPawnCases()
        {
            Section("小人實際行為");
            BuildSite("32x", "32x");
            foreach (Pawn pawn in Map.mapPawns.FreeColonistsSpawned.ToList())
            {
                AllowWork(pawn);
                ResetPawn(pawn);
                Teleport(pawn, At(20, 30));
                pawn.story.traits.allTraits.Clear();
            }
            worker = Map.mapPawns.FreeColonistsSpawned.First(p => p.CombinedDisabledWorkTags == WorkTags.None && !p.Downed);
            patient = Map.mapPawns.FreeColonistsSpawned.First(p => p != worker);
            // 隨機殖民者的舊傷與疾病會讓結果不固定
            worker.health.RemoveAllHediffs();
            patient.health.RemoveAllHediffs();
            foreach (SkillRecord skill in worker.skills.skills)
                skill.Level = 20;
            DrugPolicy policy = Current.Game.drugPolicyDatabase.MakeNewDrugPolicy();
            foreach (ThingDef drug in new[] { Def("Beer") })
            {
                policy[drug].allowedForAddiction = true;
                policy[drug].allowedForJoy = true;
            }
            worker.drugs.CurrentPolicy = policy;
            cases = MakeCases();
            caseIndex = 0;
            StartCase();
        }

        private static void StartCase()
        {
            PawnCase current = cases[caseIndex];
            keepHappy = true;
            ResetPawn(worker);
            Teleport(worker, At(8, 9));
            KeepPawnsHappy();
            fetchedBefore = REFetch.fetched;
            Job job = current.setup();
            if (current.auto)
                return;
            Check(current.name + "：有派工作", job != null);
            if (job == null)
                return;
            if (current.expected != null)
                Eq(current.name + "：工作種類", job.def, current.expected);
            if (worker.Position != At(8, 9))
                Teleport(worker, At(8, 9));
            worker.jobs.StartJob(job, JobCondition.InterruptForced);
        }

        /// <summary>全部做完時回傳 true。</summary>
        private static bool RunPawnCases()
        {
            PawnCase current = cases[caseIndex];
            if (!WaitFor(current.done, current.maxTicks))
                return false;
            bool ok = current.done();
            Check(current.name + "：完成", ok, "等了 " + waited + " tick，工作 " + worker.CurJob + "，位置 " + worker.Position + "，手上 " + worker.carryTracker.CarriedThing
                + "，背包 " + worker.inventory.innerContainer.ContentsString + "，佇列 " + worker.jobs.jobQueue.Select(q => q.job.ToString()).ToCommaList() + "；" + current.detail?.Invoke());
            if (current.fetches >= 0)
                Eq(current.name + "：取用次數", REFetch.fetched - fetchedBefore, current.fetches);
            current.after?.Invoke();
            Eq(current.name + "：沒有留下預約", REFetch.ReservationCount, 0);
            waited = 0;
            if (++caseIndex < cases.Count)
            {
                StartCase();
                return false;
            }
            keepHappy = true;
            return true;
        }

        private static Building_Bed bed;
        private static Building campfire;
        private static Building_RECrystalIncubator grower;
        private static Building_REQuantumBridge bridge;
        private static CompTransporter transporter;
        private static Apparel belt;
        private static Pawn baby;
        private static Pawn prisoner;
        private static int before;
        private static MapPortal portal;
        private static bool unloadQueued;
        private static readonly List<string> seen = new List<string>();

        private static int CarriedCount(Pawn pawn) => pawn.carryTracker.CarriedThing?.def == ThingDefOf.Steel ? pawn.carryTracker.CarriedThing.stackCount : 0;

        private static void PutInBed(Pawn pawn)
        {
            bed = Build<Building_Bed>("Bed", At(5, 6), Rot4.North);
            pawn.health.AddHediff(HediffDefOf.Anesthetic);
            pawn.jobs.Notify_TuckedIntoBed(bed);
        }

        private static void LeaveBed(Pawn pawn)
        {
            RemoveHediff(pawn, HediffDefOf.Anesthetic);
            pawn.jobs.StopAll();
            bed.Destroy();
            Teleport(pawn, At(20, 30));
        }

        private static List<PawnCase> MakeCases()
        {
            ThingDef meal = Def("MealFine");
            ThingDef beer = Def("Beer");
            ThingDef medicine = Def("MedicineIndustrial");
            var list = new List<PawnCase>();

            list.Add(new PawnCase
            {
                name = "插入儲存單元", expected = REDefOf.RWARE_InsertStorageUnit, fetches = 0,
                setup = () =>
                {
                    Thing unit = GenSpawn.Spawn(Unit("8x"), At(9, 8), Map);
                    unit.SetForbidden(false, false);
                    Check("右鍵單元有選項", REInsertUnit.OptionsForUnit(worker, unit).Any(o => !o.Disabled));
                    Check("右鍵陣列有選項", REInsertUnit.OptionsForArray(worker, array).Any(o => !o.Disabled));
                    return REInsertUnit.MakeJob(worker, unit, array);
                },
                done = () => array.UnitCount == 3
            });
            list.Add(new PawnCase
            {
                name = "搬運到終端", fetches = 0, auto = true,
                setup = () =>
                {
                    AllowWork(worker, WorkTypeDefOf.Hauling);
                    Put(ThingDefOf.Steel, 40, At(9, 8));
                    return null;
                },
                done = () => Digital(ThingDefOf.Steel) == 40,
                after = () => AllowWork(worker)
            });
            list.Add(new PawnCase
            {
                name = "吃飯", expected = REDefOf.RWARE_FetchToIngest,
                setup = () =>
                {
                    Store(meal, 10);
                    keepHappy = false;
                    worker.needs.food.CurLevelPercentage = 0.15f;
                    return Give(Giver<JobGiver_GetFood>(), worker);
                },
                done = () => worker.needs.food.CurLevelPercentage > 0.5f,
                after = () => Eq("吃飯：只拿一份", Digital(meal), 9)
            });
            list.Add(new PawnCase
            {
                name = "隨身攜帶藥品", expected = REDefOf.RWARE_FetchToInventory,
                setup = () =>
                {
                    Store(medicine, 20);
                    worker.inventoryStock.SetThingForGroup(InventoryStockGroupDefOf.Medicine, medicine);
                    worker.inventoryStock.SetCountForGroup(InventoryStockGroupDefOf.Medicine, 2);
                    worker.mindState.nextInventoryStockTick = 0;
                    return Give(Giver<JobGiver_TakeForInventoryStock>(), worker);
                },
                done = () => worker.inventory.innerContainer.TotalStackCountOfDef(medicine) == 2,
                after = () => worker.inventoryStock.SetCountForGroup(InventoryStockGroupDefOf.Medicine, 0)
            });
            list.Add(new PawnCase
            {
                name = "治療", expected = REDefOf.RWARE_FetchToInventory,
                setup = () =>
                {
                    patient.playerSettings.medCare = MedicalCareCategory.Best;
                    PutInBed(patient);
                    before = Digital(medicine);
                    for (int i = 0; i < 3; i++)
                        patient.health.AddHediff(HediffDefOf.Cut, patient.RaceProps.body.corePart).Severity = 4f;
                    return Scan("DoctorTendToHumanlikes", worker, patient);
                },
                done = () => !patient.health.HasHediffsNeedingTend(),
                detail = () => "病人 " + patient.CurJob + " 在床=" + patient.InBed() + " 倒地=" + patient.Downed + " " + patient.Position + " 床=" + bed.Position,
                after = () => Check("治療：用掉數位的藥", Digital(medicine) < before)
            });
            list.Add(new PawnCase
            {
                name = "餵病人", expected = REDefOf.RWARE_FetchToInventory,
                setup = () =>
                {
                    keepHappy = false;
                    patient.needs.food.CurLevelPercentage = 0.1f;
                    return Scan("DoctorFeedHumanlikes", worker, patient);
                },
                done = () => patient.needs.food.CurLevelPercentage > 0.5f,
                after = () => LeaveBed(patient)
            });
            list.Add(new PawnCase
            {
                name = "建造", auto = true,
                setup = () =>
                {
                    Blueprint blueprint = GenConstruct.PlaceBlueprintForBuild(ThingDefOf.Wall, At(8, 6), Map, Rot4.North, Faction.OfPlayer, ThingDefOf.Steel);
                    Check("建造：不算缺少材料", Map.itemAvailability.ThingsAvailableAnywhere(ThingDefOf.Steel, 5, worker) && !Map.itemAvailability.ThingsAvailableAnywhere(ThingDefOf.Uranium, 5, worker));
                    AllowWork(worker, WorkTypeDefOf.Construction);
                    Eq("建造：工作種類", Scan("ConstructDeliverResourcesToBlueprints", worker, blueprint)?.def, REDefOf.RWARE_FetchToHands);
                    return null;
                },
                done = () => At(8, 6).GetEdifice(Map)?.def == ThingDefOf.Wall,
                after = () =>
                {
                    AllowWork(worker);
                    Eq("建造：剛好用 5 個", Digital(ThingDefOf.Steel), 35);
                }
            });
            list.Add(new PawnCase
            {
                name = "加燃料", expected = REDefOf.RWARE_FetchToRefuel,
                setup = () =>
                {
                    Store(ThingDefOf.WoodLog, 60);
                    campfire = Build<Building>("Campfire", At(8, 6 - 1));
                    CompRefuelable fuel = campfire.GetComp<CompRefuelable>();
                    fuel.ConsumeFuel(fuel.Fuel);
                    return RefuelWorkGiverUtility.RefuelJob(worker, campfire, true);
                },
                done = () => campfire.GetComp<CompRefuelable>().Fuel > 10f,
                after = () => campfire.Destroy()
            });
            list.Add(new PawnCase
            {
                name = "換衣服", expected = REDefOf.RWARE_FetchToWear,
                setup = () =>
                {
                    foreach (Apparel worn in worker.apparel.WornApparel.Where(a => a.def.apparel.layers.Contains(ApparelLayerDefOf.Overhead) || a.def.defName.Contains("Smokepop")).ToList())
                        worn.Destroy();
                    Thing hat = Make(Def("Apparel_CowboyHat"));
                    hat.TryGetComp<CompQuality>().SetQuality(QualityCategory.Masterwork, ArtGenerationContext.Colony);
                    StoreThing(hat);
                    worker.outfits.CurrentApparelPolicy.filter.SetAllow(Def("Apparel_CowboyHat"), true);
                    worker.mindState.nextApparelOptimizeTick = 0;
                    return Give(Giver<JobGiver_OptimizeApparel>(), worker);
                },
                done = () => worker.apparel.WornApparel.Any(a => a.def.defName == "Apparel_CowboyHat")
            });
            list.Add(new PawnCase
            {
                name = "裝填", expected = REDefOf.RWARE_FetchToReload,
                setup = () =>
                {
                    Store(ThingDefOf.Chemfuel, 60);
                    belt = (Apparel)Make(Def("Apparel_SmokepopBelt"));
                    worker.apparel.Wear(belt);
                    CompApparelReloadable reload = belt.GetComp<CompApparelReloadable>();
                    while (reload.RemainingCharges > 0)
                        reload.UsedOnce();
                    return Give(Giver<JobGiver_Reload>(), worker);
                },
                done = () => belt.GetComp<CompApparelReloadable>().RemainingCharges > 0,
                after = () => belt.Destroy()
            });
            list.Add(new PawnCase
            {
                name = "娛樂喝酒", expected = REDefOf.RWARE_FetchToIngest,
                setup = () =>
                {
                    Store(beer, 25);
                    worker.needs.joy.CurLevel = 0.1f;
                    return DefDatabase<JoyGiverDef>.GetNamed("TakeDrug").Worker.TryGiveJob(worker);
                },
                done = () => worker.health.hediffSet.HasHediff(HediffDefOf.AlcoholHigh)
            });
            list.Add(new PawnCase
            {
                name = "成癮需求", expected = REDefOf.RWARE_FetchToIngest,
                setup = () =>
                {
                    worker.health.RemoveAllHediffs();
                    worker.health.AddHediff(HediffDef.Named("AlcoholAddiction"));
                    keepHappy = false;
                    foreach (Need_Chemical need in worker.needs.AllNeeds.OfType<Need_Chemical>())
                        need.CurLevel = 0f;
                    return Give(Giver<JobGiver_SatisfyChemicalNeed>(), worker);
                },
                done = () => worker.health.hediffSet.HasHediff(HediffDefOf.AlcoholHigh),
                after = () => RemoveHediff(worker, HediffDef.Named("AlcoholAddiction"))
            });
            list.Add(new PawnCase
            {
                name = "血原質", expected = REDefOf.RWARE_FetchToIngest,
                setup = () =>
                {
                    Store(ThingDefOf.HemogenPack, 5);
                    Gene gene = worker.genes.AddGene(DefDatabase<GeneDef>.GetNamed("Hemogenic"), true);
                    ((Gene_Hemogen)gene).Value = 0.05f;
                    return Give(Giver<JobGiver_GetHemogen>(), worker);
                },
                done = () => worker.genes.GetFirstGeneOfType<Gene_Hemogen>().Value > 0.2f,
                after = () => worker.genes.RemoveGene(worker.genes.GetFirstGeneOfType<Gene_Hemogen>())
            });
            list.Add(new PawnCase
            {
                name = "餵嬰兒", expected = REDefOf.RWARE_FetchToFeedBaby,
                setup = () =>
                {
                    Store(Def("BabyFood"), 40);
                    baby = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, allowDowned: true, developmentalStages: DevelopmentalStage.Newborn));
                    GenSpawn.Spawn(baby, At(6, 8), Map);
                    keepHappy = false;
                    baby.needs.food.CurLevelPercentage = 0.1f;
                    Thing food = ChildcareUtility.FindBabyFoodForBaby(worker, baby);
                    Check("餵嬰兒：找到數位食物", REFetch.IsDigital(food), food);
                    return ChildcareUtility.MakeBottlefeedJob(baby, food);
                },
                done = () => baby.needs.food.CurLevelPercentage > 0.3f,
                detail = () => "嬰兒飽食 " + baby.needs.food.CurLevelPercentage + " " + worker.jobs.curDriver?.GetReport(),
                after = () => RemovePawn(baby)
            });
            list.Add(new PawnCase
            {
                name = "送飯給囚犯", expected = REDefOf.RWARE_FetchToInventory,
                setup = () =>
                {
                    BuildRoom(3, 14, 21f);
                    var prisonBed = Build<Building_Bed>("Bed", At(6, 17), Rot4.North);
                    prisonBed.ForOwnerType = BedOwnerType.Prisoner;
                    Map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
                    prisonBed.GetRoom().Notify_RoomShapeChanged();
                    prisoner = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
                    GenSpawn.Spawn(prisoner, At(5, 17), Map);
                    prisoner.SetFaction(null);
                    prisoner.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
                    prisoner.inventory.innerContainer.ClearAndDestroyContents();
                    keepHappy = false;
                    prisoner.needs.food.CurLevelPercentage = 0.2f;
                    AllowWork(worker, WorkTypeDefOf.Warden);
                    report.AppendLine("    囚犯：牢房=" + prisoner.Position.IsInPrisonCell(Map) + " 可送飯=" + prisoner.guest.CanBeBroughtFood + " 囚犯=" + prisoner.IsPrisonerOfColony + " 要餵=" + WardenFeedUtility.ShouldBeFed(prisoner) + " 可預約=" + worker.CanReserveAndReach(prisoner, PathEndMode.OnCell, Danger.Some));
                    return Scan("DeliverFoodToPrisoner", worker, prisoner);
                },
                done = () => prisoner.needs.food.CurLevelPercentage > 0.5f || prisoner.GetRoom()?.ContainedAndAdjacentThings.Any(t => t.def == meal && t.Spawned) == true,
                after = () =>
                {
                    AllowWork(worker);
                    RemovePawn(prisoner);
                    foreach (IntVec3 cell in new CellRect(At(3, 14).x, At(3, 14).z, 7, 7))
                    {
                        Map.roofGrid.SetRoof(cell, null);
                        foreach (Thing thing in cell.GetThingList(Map).Where(t => !(t is Pawn) && t.def.destroyable && t.def.category != ThingCategory.Filth).ToList())
                        {
                            if (!thing.Destroyed)
                                thing.Destroy();
                        }
                    }
                }
            });
            list.Add(new PawnCase
            {
                name = "裝載運輸艙", expected = REDefOf.RWARE_FetchToTransporter,
                setup = () =>
                {
                    var pod = Build<Building>("TransportPod", At(7, 5));
                    transporter = pod.GetComp<CompTransporter>();
                    Thing steel = REDigital.DigitalThings(Net).First(t => t.def == ThingDefOf.Steel);
                    Check("裝載視窗的清單有數位物品", CaravanFormingUtility.AllReachableColonyItems(Map).Contains(steel));
                    TransporterUtility.InitiateLoading(new[] { transporter });
                    var row = new TransferableOneWay();
                    row.things.Add(steel);
                    transporter.AddToTheToLoadList(row, 20);
                    return LoadTransportersJobUtility.JobOnTransporter(worker, transporter);
                },
                done = () => transporter.innerContainer.TotalStackCountOfDef(ThingDefOf.Steel) == 20,
                after = () =>
                {
                    Check("裝載：待裝清單清空", transporter.leftToLoad.NullOrEmpty() || transporter.leftToLoad.All(r => r.CountToTransfer <= 0));
                    transporter.CancelLoad();
                    transporter.parent.Destroy();
                }
            });
            list.Add(new PawnCase
            {
                name = "裝載傳送門", auto = true, fetches = -1, maxTicks = 6000,
                setup = () =>
                {
                    portal = Build<MapPortal>("AncientHatch", At(7, 5));
                    Store(ThingDefOf.Steel, 60);
                    before = Digital(ThingDefOf.Steel);
                    var dialog = new Dialog_EnterPortal(portal);
                    AccessTools.Method(typeof(Dialog_EnterPortal), "CalculateAndRecacheTransferables").Invoke(dialog, null);
                    var rows = (List<TransferableOneWay>)AccessTools.Field(typeof(Dialog_EnterPortal), "transferables").GetValue(dialog);
                    TransferableOneWay row = rows.FirstOrDefault(r => r.ThingDef == ThingDefOf.Steel && r.things.Any(REFetch.IsDigital));
                    Check("傳送門：視窗列出數位物品", row != null);
                    if (row == null)
                        return null;
                    row.AdjustTo(20);
                    AccessTools.Method(typeof(Dialog_EnterPortal), "TryAccept").Invoke(dialog, null);
                    Eq("傳送門：派取用工作", EnterPortalUtility.JobOnPortal(worker, portal).def, REDefOf.RWARE_FetchToTransporter);
                    // 兩個人一起裝，總數不能超過
                    Teleport(patient, At(9, 9));
                    AllowWork(worker, WorkTypeDefOf.Hauling);
                    AllowWork(patient, WorkTypeDefOf.Hauling);
                    return null;
                },
                done = () => portal != null && !portal.LoadInProgress && portal.PocketMap != null,
                detail = () => "另一人 " + patient.CurJob + "；還要裝 " + portal.leftToLoad?.Select(r => r.ToString()).ToCommaList(),
                after = () =>
                {
                    AllowWork(worker);
                    AllowWork(patient);
                    Eq("傳送門：另一邊收到 20", portal.PocketMap?.listerThings.ThingsOfDef(ThingDefOf.Steel).Where(t => t.Position.InHorDistOf(portal.exit.Position, 6f)).Sum(t => t.stackCount), 20);
                    Eq("傳送門：網路與手上沒有多拿", Digital(ThingDefOf.Steel) + CarriedCount(worker) + CarriedCount(patient), before - 20);
                    Check("傳送門：沒有誤報裝不下去", !portal.notifiedCantLoadMore);
                    Map pocket = portal.PocketMap;
                    Thing.allowDestroyNonDestroyable = true;
                    portal.Destroy();
                    Thing.allowDestroyNonDestroyable = false;
                    if (pocket != null && Find.Maps.Contains(pocket))
                        PocketMapUtility.DestroyPocketMap(pocket);
                    ResetPawn(patient);
                    Teleport(patient, At(20, 30));
                }
            });
            if (ModsConfig.IsActive("mehni.pickupandhaul"))
            {
                list.Add(new PawnCase
                {
                    name = "背包有待卸的東西時先吃", auto = true,
                    setup = () =>
                    {
                        keepHappy = false;
                        Store(meal, 3);
                        Thing hauled = Make(ThingDefOf.WoodLog);
                        hauled.stackCount = 10;
                        worker.inventory.innerContainer.TryAdd(hauled);
                        ThingComp comp = worker.AllComps.First(c => c.GetType().Name == "CompHauledToInventory");
                        AccessTools.Method(comp.GetType(), "RegisterHauledItem").Invoke(comp, new object[] { hauled });
                        worker.needs.food.CurLevelPercentage = 0.15f;
                        seen.Clear();
                        return null;
                    },
                    done = () =>
                    {
                        string now = worker.CurJobDef?.defName;
                        // 兩個工作之間會有一瞬間在站著等，不算
                        if (now != null && now != "Wait_MaintainPosture" && (seen.Count == 0 || seen[seen.Count - 1] != now))
                        {
                            seen.Add(now);
                            if (now == REDefOf.RWARE_FetchToIngest.defName)
                                unloadQueued = worker.jobs.jobQueue.Any(q => q.job.def.defName == "UnloadYourHauledInventory");
                        }
                        return worker.needs.food.CurLevelPercentage > 0.5f && seen.Contains("UnloadYourHauledInventory");
                    },
                    detail = () => seen.ToCommaList(),
                    after = () =>
                    {
                        report.AppendLine("    順序：" + seen.ToCommaList());
                        Check("先吃：取用時卸貨已經在排隊", unloadQueued);
                        Eq("先吃：取用後馬上吃", seen.SkipWhile(j => j != REDefOf.RWARE_FetchToIngest.defName).Skip(1).FirstOrDefault(), "Ingest");
                    }
                });
            }
            list.Add(new PawnCase
            {
                name = "組成旅隊", auto = true,
                setup = () =>
                {
                    foreach (Thing thing in Map.listerThings.ThingsOfDef(ThingDefOf.Steel).Where(t => arena.Contains(t.Position)).ToList())
                        thing.Destroy();
                    Thing digital = REDigital.DigitalThings(Net).First(t => t.def == ThingDefOf.WoodLog);
                    before = Digital(ThingDefOf.WoodLog);
                    var row = new TransferableOneWay();
                    row.things.Add(digital);
                    row.AdjustTo(12);
                    RCellFinder.TryFindRandomExitSpot(worker, out IntVec3 exit);
                    PlanetTile next = PlanetTile.Invalid;
                    var neighbors = new List<PlanetTile>();
                    Find.WorldGrid.GetTileNeighbors(Map.Tile, neighbors);
                    next = neighbors.First(t => !Find.World.Impassable(t));
                    CaravanFormingUtility.StartFormingCaravan(new List<Pawn> { worker }, new List<Pawn>(), Faction.OfPlayer, new List<TransferableOneWay> { row }, At(7, 8), exit, Map.Tile, next);
                    return null;
                },
                done = () => worker.inventory.innerContainer.TotalStackCountOfDef(ThingDefOf.WoodLog) == 12,
                after = () =>
                {
                    Eq("旅隊：網路少 12", Digital(ThingDefOf.WoodLog), before - 12);
                    if (worker.GetLord() != null)
                        CaravanFormingUtility.StopFormingCaravan(worker.GetLord());
                }
            });
            list.Add(new PawnCase
            {
                name = "供應中樞製作", auto = true, fetches = 0, maxTicks = 8000,
                setup = () =>
                {
                    bench = Build<Building_WorkTable>("RWARE_ComponentBench", At(16, 18));
                    hub = Build<Building_RESupplyHub>("RWARE_SupplyHub", At(20, 17));
                    PowerUp();
                    Store(REDefOf.RWARE_RymtusFlawed, 6);
                    Store(Def("BlocksGranite"), 40);
                    Bill_Production bill = AddBill("RWARE_MakeEmbryo_Flawed");
                    bill.SetStoreMode(REDefOf.RWARE_StoreInNetwork);
                    before = RESupply.supplied;
                    AllowWork(worker, WorkTypeDefOf.Crafting);
                    Teleport(worker, At(16, 21));
                    return null;
                },
                done = () => Digital(REDefOf.RWARE_RymtusEmbryo) == 5,
                detail = () => "工作台有電=" + bench.CurrentlyUsableForBills() + " 中樞=" + RESupply.HubOf(bench) + " 找得到材料=" + FindIngredients(bench.billStack[0], worker, out _) + " 派工=" + Scan("RWARE_DoBillsComponentBench", worker, bench),
                after = () =>
                {
                    AllowWork(worker);
                    Eq("製作：材料由中樞供應", RESupply.supplied - before, 2);
                    Check("製作：用量正確", Digital(REDefOf.RWARE_RymtusFlawed) == 5 && Digital(Def("BlocksGranite")) == 30, Digital(REDefOf.RWARE_RymtusFlawed) + " / " + Digital(Def("BlocksGranite")));
                    Eq("製作：成品沒有留在地上", CountOnMap(REDefOf.RWARE_RymtusEmbryo), 0);
                    bench.Destroy();
                    hub.Destroy();
                }
            });
            list.Add(new PawnCase
            {
                name = "裝入催生器", expected = REDefOf.RWARE_FetchToHands,
                setup = () =>
                {
                    grower = Build<Building_RECrystalIncubator>("RWARE_CrystalIncubator", At(7, 5));
                    return Scan("RWARE_FillIncubatorWork", worker, grower);
                },
                done = () => grower.EmbryoCount == 5
            });
            list.Add(new PawnCase
            {
                name = "採收催生器", expected = REDefOf.RWARE_HarvestIncubator, fetches = 0,
                setup = () =>
                {
                    Check("採收：長好前沒有工作", Scan("RWARE_HarvestIncubatorWork", worker, grower) == null);
                    grower.Progress = 1f;
                    return Scan("RWARE_HarvestIncubatorWork", worker, grower);
                },
                done = () => CountOnMap(REDefOf.RWARE_RymtusFlawless) == 5,
                after = () =>
                {
                    Eq("採收：清空", grower.Count, 0);
                    grower.Destroy();
                }
            });
            list.Add(new PawnCase
            {
                name = "插入同步卡", expected = REDefOf.RWARE_InsertSyncCard, fetches = 0,
                setup = () =>
                {
                    bridge = Build<Building_REQuantumBridge>("RWARE_QuantumBridge", At(6, 13));
                    Thing card = GenSpawn.Spawn(ThingMaker.MakeThing(REDefOf.RWARE_SyncCard), At(9, 8), Map);
                    card.SetForbidden(false, false);
                    Check("沒插卡時說明", bridge.GetInspectString().Contains("RWARE_BridgeNoCard".Translate()));
                    Check("右鍵量子橋有選項", FloatMenuOptionProvider_InsertSyncCard.Options(worker, bridge).Any(o => !o.Disabled));
                    Job job = JobMaker.MakeJob(REDefOf.RWARE_InsertSyncCard, card, bridge);
                    job.count = 1;
                    return job;
                },
                done = () => bridge.Card != null,
                after = () =>
                {
                    Check("插卡：有編號", bridge.LinkId > 0);
                    Check("插卡：已有卡時不能再插", FloatMenuOptionProvider_InsertSyncCard.Options(worker, bridge).All(o => o.Disabled));
                    bridge.EjectCard();
                    Check("退出同步卡", bridge.Card == null && Map.listerThings.ThingsOfDef(REDefOf.RWARE_SyncCard).Count == 1);
                    bridge.Destroy();
                }
            });
            list.Add(new PawnCase
            {
                name = "綁定無線終端", expected = REDefOf.RWARE_BindWireless, fetches = 0,
                setup = () =>
                {
                    Check("沒戴時沒有選項", FloatMenuOptionProvider_BindWireless.OptionFor(worker, terminal) == null);
                    worker.apparel.Wear((Apparel)Make(REDefOf.RWARE_WirelessTerminal));
                    worker.outfits.forcedHandler.SetForced((Apparel)REWireless.WornBy(worker).parent, true);
                    Check("沒綁定時不能用", REWireless.UsableNet(worker) == 0);
                    Check("右鍵終端有選項", FloatMenuOptionProvider_BindWireless.OptionFor(worker, terminal)?.Disabled == false);
                    return JobMaker.MakeJob(REDefOf.RWARE_BindWireless, terminal);
                },
                done = () => REWireless.WornBy(worker).BoundNetwork == Net
            });
            list.Add(new PawnCase
            {
                name = "無線取用吃飯", expected = REDefOf.RWARE_FetchToIngest,
                setup = () =>
                {
                    keepHappy = false;
                    Ticks(1);
                    Eq("同地圖不用發信器", REWireless.UsableNet(worker), Net);
                    worker.needs.food.CurLevelPercentage = 0.15f;
                    Job job = Give(Giver<JobGiver_GetFood>(), worker);
                    Check("無線：不用走到終端", job != null && !job.targetA.IsValid);
                    return job;
                },
                done = () => worker.needs.food.CurLevelPercentage > 0.5f
            });
            return list;
        }

        private static void RemoveHediff(Pawn pawn, HediffDef def)
        {
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs.Where(h => h.def == def).ToList())
                pawn.health.RemoveHediff(hediff);
        }

        // ───────── 不會去終端的情況 ─────────

        private static void TestFetchRules()
        {
            Section("取用的條件");
            foreach (Apparel worn in worker.apparel.WornApparel.Where(a => a.def == REDefOf.RWARE_WirelessTerminal).ToList())
                worn.Destroy();
            Ticks(1);
            ResetPawn(worker);
            Teleport(worker, At(8, 9));
            ThingDef mealDef = Def("MealFine");
            Job Hungry()
            {
                REFetch.ClearCache();
                worker.needs.food.CurLevelPercentage = 0.15f;
                return Give(Giver<JobGiver_GetFood>(), worker);
            }
            bool Fetches() => REFetch.IsFetchJob(Hungry());
            Check("一般情況會去終端", Fetches());
            terminal.SetAllowed(WarehubTerminalUsers.Colonist, false);
            Check("終端不允許殖民者時不去", !Fetches());
            terminal.SetAllowed(WarehubTerminalUsers.Colonist, true);
            if (terminal.GetComp<CompForbiddable>() != null)
            {
                terminal.SetForbidden(true, false);
                Check("終端被禁止時不去", !Fetches());
                terminal.SetForbidden(false, false);
            }
            controller.Power.PowerOn = false;
            Check("網路離線時不去", !Fetches());
            PowerUp();
            Thing near = Put(mealDef, 1, At(8, 8));
            Check("腳邊的一樣好就用腳邊的", Hungry()?.targetA.Thing == near);
            near.Destroy();
            Thing potato = Put(Def("RawPotatoes"), 20, At(8, 8));
            Check("終端的比較好就去終端", Fetches());
            potato.Destroy();
            Thing lavish = Put(Def("MealLavish"), 1, At(12, 6));
            Check("地圖上的比較好就用地圖上的", Hungry()?.targetA.Thing == lavish);
            lavish.Destroy();
            FoodPolicy policy = Current.Game.foodRestrictionDatabase.MakeNewFoodRestriction();
            policy.filter.SetDisallowAll();
            FoodPolicy old = worker.foodRestriction.CurrentFoodPolicy;
            worker.foodRestriction.CurrentFoodPolicy = policy;
            Check("飲食政策不允許時不去", !Fetches());
            worker.foodRestriction.CurrentFoodPolicy = old;

            // 只剩一份：別人已經預約就不派
            terminal.Extract(new WarehubEntryKey(mealDef), 999, true);
            foreach (Thing thing in Map.listerThings.ThingsOfDef(mealDef).ToList())
                thing.Destroy();
            foreach (Thing thing in REDigital.DigitalThings(Net).Where(t => t.def.IsNutritionGivingIngestible).ToList())
                thing.Destroy();
            REDigital.Notify_ContentsChanged();
            Store(mealDef, 1);
            Job first = Hungry();
            Check("只剩一份時第一個人可以", REFetch.IsFetchJob(first));
            worker.jobs.StartJob(first, JobCondition.InterruptForced);
            Pawn other = patient;
            ResetPawn(other);
            Teleport(other, At(9, 9));
            REFetch.ClearCache();
            other.needs.food.CurLevelPercentage = 0.15f;
            Check("第二個人不會去搶", !REFetch.IsFetchJob(Give(Giver<JobGiver_GetFood>(), other)));
            // 走到之前被拿走：工作結束，不報錯
            terminal.Extract(new WarehubEntryKey(mealDef), 1, true);
            Ticks(200);
            Check("途中被取走時工作結束", !REFetch.IsFetchJob(worker.CurJob) && REFetch.ReservationCount == 0, worker.CurJob);
            Teleport(other, At(20, 30));
            Check("不在餵別人的工作裡找不到數位食物", !FoodUtility.TryFindBestFoodSourceFor(worker, other, false, out Thing source, out _) || !REFetch.IsDigital(source));

            // 動物的食物只在訓練、馴服的工作裡
            Store(Def("Hay"), 40);
            Pawn animal = PawnGenerator.GeneratePawn(PawnKindDef.Named("Muffalo"));
            GenSpawn.Spawn(animal, At(12, 6), Map);
            REFetch.ClearCache();
            var tame = DefDatabase<WorkGiverDef>.GetNamed("Tame").Worker;
            foreach (Thing food in Map.listerThings.ThingsInGroup(ThingRequestGroup.FoodSourceNotPlantOrTree).Where(t => t.Spawned && t.def.category == ThingCategory.Item).ToList())
                food.SetForbidden(true, false);
            var tameJob = (Job)AccessTools.Method(typeof(WorkGiver_InteractAnimal), "TakeFoodForAnimalInteractJob").Invoke(tame, new object[] { worker, animal });
            Eq("馴服的食物從終端拿", tameJob?.def, REDefOf.RWARE_FetchToInventory);
            Check("範圍標記有歸零", REFoodRules.animalScope == 0 && REFoodRules.feedScope == 0);
            RemovePawn(animal);

            // 基因化學依賴
            GeneDef dependency = DefDatabase<GeneDef>.AllDefs.First(g => g.chemical?.defName == "Alcohol" && g.geneClass == typeof(Gene_ChemicalDependency));
            RemoveHediff(worker, HediffDefOf.AlcoholHigh);
            Store(Def("Beer"), 5);
            Gene gene = worker.genes.AddGene(dependency, true);
            Hediff need = worker.health.hediffSet.hediffs.OfType<Hediff_ChemicalDependency>().First();
            need.Severity = 1.2f;
            report.AppendLine("    依賴：嚴重度 " + need.Severity + " 倒地=" + worker.Downed + " 啤酒=" + Digital(Def("Beer")) + " 政策=" + worker.drugs.CurrentPolicy[Def("Beer")].allowedForAddiction);
            Eq("化學依賴從終端拿", Give(Giver<JobGiver_SatifyChemicalDependency>(), worker)?.def, REDefOf.RWARE_FetchToIngest);
            worker.genes.RemoveGene(gene);
        }
    }
}
