using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub.AppliedRimEnergy.DevTest
{
    /// <summary>
    /// 開發用自動測試。只有環境變數 RIMENERGY_DEVTEST（結果檔路徑）有設定時才會動作，一般遊玩完全不執行。
    /// 測試會清空地圖中央並存檔讀檔，所以一定要搭配獨立的存檔資料夾（-savedatafolder）。
    /// </summary>
    public partial class RimEnergyDevTest : GameComponent
    {
        private static readonly string OutputPath = Environment.GetEnvironmentVariable("RIMENERGY_DEVTEST");
        private static bool Enabled => !OutputPath.NullOrEmpty();

        // 讀檔會產生新的 GameComponent，進度放在靜態欄位
        private static int stage;
        private static int waited;
        private static int passed;
        private static int failed;
        private static string section = "";
        private static readonly StringBuilder report = new StringBuilder();
        private static readonly HashSet<string> seenLog = new HashSet<string>();
        private static bool finished;

        private const int TicksPerFrame = 40;

        public RimEnergyDevTest(Game game)
        {
        }

        private static Map Map => Find.CurrentMap;

        public override void GameComponentUpdate()
        {
            if (!Enabled || finished || Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null)
                return;
            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            CollectLog();
            try
            {
                if (DemoOnly)
                    RunDemo();
                else
                    RunStage();
            }
            catch (Exception e)
            {
                Check("沒有例外（stage " + stage + "）", false, e.ToString());
                Finish();
            }
        }

        private static void Section(string name)
        {
            section = name;
            report.AppendLine().AppendLine("[" + name + "]");
        }

        private static void Check(string name, bool ok, object detail = null)
        {
            if (ok)
                passed++;
            else
                failed++;
            report.AppendLine((ok ? "PASS " : "FAIL ") + name + (ok || detail == null ? "" : "  << " + detail));
            if (!ok && failed <= 3 && Current.ProgramState == ProgramState.Playing && Find.CurrentMap != null)
                DumpScene();
        }

        /// <summary>失敗時記下現場，偶發的干擾（敵人、火災、事件）才查得出來。</summary>
        private static void DumpScene()
        {
            foreach (Pawn p in Map.mapPawns.AllPawnsSpawned.Where(p => p.Faction == Faction.OfPlayer || p.HostileTo(Faction.OfPlayer) || arena.Contains(p.Position)))
                report.AppendLine("    現場 " + p + " " + p.kindDef.defName + " " + p.Faction + " 敵對=" + p.HostileTo(Faction.OfPlayer) + " " + p.Position + " 倒地=" + p.Downed + " 精神=" + p.MentalStateDef + " " + p.CurJob
                    + " 手上=" + p.carryTracker?.CarriedThing + " 背包=" + p.inventory?.innerContainer?.ContentsString);
            foreach (Thing t in Map.listerThings.AllThings.Where(t => t is Fire || (arena.Contains(t.Position) && t.def.category == ThingCategory.Item) || t is Building_WarehubStorage))
                report.AppendLine("    物品 " + t.LabelCap + " " + t.Position + ((t as Building_WarehubStorage)?.StoredThings.Select(x => x.LabelCap).ToCommaList() ?? ""));
            foreach (IArchivable a in Find.Archive.ArchivablesListForReading.Skip(Mathf.Max(0, Find.Archive.ArchivablesListForReading.Count - 6)))
                report.AppendLine("    訊息 " + a.CreatedTicksGame + " " + a.ArchivedLabel);
            report.AppendLine("    tick " + Find.TickManager.TicksGame + "，天氣 " + Map.weatherManager.curWeather + "，狀態 " + Map.gameConditionManager.ActiveConditions.Select(c => c.def.defName).ToCommaList());
        }

        private static void Eq<T>(string name, T actual, T expected)
        {
            Check(name, EqualityComparer<T>.Default.Equals(actual, expected), "actual=" + actual + " expected=" + expected);
        }

        /// <summary>把過程中的錯誤與警告記下來，最後逐條列出。</summary>
        private static void CollectLog()
        {
            foreach (LogMessage message in Log.Messages)
            {
                if (message.type == LogMessageType.Message)
                    continue;
                string line = message.type + ": " + message.text + "\n" + message.StackTrace;
                if (seenLog.Add(line))
                    logLines.Add(line);
            }
        }

        private static int logBeforeTest;
        private static readonly List<string> logLines = new List<string>();

        /// <summary>測試自己移除過的小人。</summary>
        private static readonly HashSet<string> removedPawns = new HashSet<string>();

        private static void RemovePawn(Pawn pawn)
        {
            // 正在開火的敵人被移除後，原版仍會存它的動作，卻找不到已消失的武器
            pawn.stances?.CancelBusyStanceHard();
            removedPawns.Add(pawn.GetUniqueLoadID());
            pawn.Destroy();
        }

        /// <summary>
        /// 原版世界人物的親屬有時已經被原版清掉，存檔時會有這個警告；存檔由測試呼叫，所以堆疊裡有測試的名字。
        /// 測試移除過的小人不算在內，那種還是失敗。
        /// </summary>
        private static bool IsVanillaRelationWarning(string line)
        {
            const string start = "Warning: Object with load ID ";
            if (!line.StartsWith(start) || !line.Contains("(xml node name: otherPawn) but is not deep-saved"))
                return false;
            string id = line.Substring(start.Length).Split(' ')[0];
            return id.StartsWith("Thing_Human") && !removedPawns.Contains(id);
        }

        private static void Finish()
        {
            finished = true;
            CollectLog();
            Section("記錄檔");
            foreach (string line in logLines.Where(IsVanillaRelationWarning))
                report.AppendLine("  （原版世界人物的關係警告，不算）" + line.Split('\n')[0]);
            List<string> ours = logLines.Where(l => !IsVanillaRelationWarning(l)).Where(l => l.IndexOf("warehub", StringComparison.OrdinalIgnoreCase) >= 0 || l.IndexOf("rimenergy", StringComparison.OrdinalIgnoreCase) >= 0 || l.IndexOf("RWARE_", StringComparison.Ordinal) >= 0).ToList();
            // 載入期間其他模組自己的錯誤不算，但和本模組有關的都算
            List<string> errors = logLines.Skip(logBeforeTest).Where(l => l.StartsWith("Error")).ToList();
            Eq("沒有和本模組或 RimWarehub 有關的錯誤或警告", ours.Count, 0);
            Eq("測試期間沒有任何錯誤", errors.Count, 0);
            foreach (string line in ours.Concat(errors).Distinct())
                report.AppendLine("  LOG " + line.Replace("\n", "\n      "));
            report.AppendLine().AppendLine("RESULT passed=" + passed + " failed=" + failed);
            File.WriteAllText(OutputPath, report.ToString());
            Root.Shutdown();
        }

        private static void Next(int nextStage)
        {
            stage = nextStage;
            waited = 0;
            // 中途卡住時看得到進度
            File.WriteAllText(OutputPath, report + "\n(stage " + stage + ")");
        }

        /// <summary>推進遊戲時間直到條件成立或超過上限。回傳是否該繼續（條件成立或逾時）。</summary>
        private static bool WaitFor(Func<bool> done, int maxTicks)
        {
            if (done())
                return true;
            for (int i = 0; i < TicksPerFrame; i++)
            {
                Find.TickManager.DoSingleTick();
                waited++;
                TraceJob();
                if (waited % 60 == 0 && keepHappy)
                    KeepPawnsHappy();
                if (done())
                    return true;
            }
            return waited >= maxTicks;
        }

        private static Job lastJob;
        private const int TraceStage = -1;

        /// <summary>記下搬運小人換了哪些工作，方便查行為不如預期的原因。</summary>
        private static void TraceJob()
        {
            Pawn pawn = Colonist();
            if (stage != TraceStage || pawn.CurJob == lastJob)
                return;
            lastJob = pawn.CurJob;
            report.AppendLine("  [" + waited + "] " + pawn.Position + " " + lastJob);
        }

        private static void Ticks(int count)
        {
            for (int i = 0; i < count; i++)
                Find.TickManager.DoSingleTick();
        }

        private static void KeepPawnsHappy()
        {
            foreach (Pawn pawn in Map.mapPawns.FreeColonistsSpawned.ToList())
            {
                if (pawn.needs == null)
                    continue;
                foreach (Need need in pawn.needs.AllNeeds)
                    need.CurLevelPercentage = 1f;
            }
        }

        // ───────── 場地 ─────────

        private static CellRect arena;
        private static IntVec3 origin;

        private static IntVec3 At(int x, int z) => origin + new IntVec3(x, 0, z);

        /// <summary>隨機地圖的古代遺跡會醒來攻擊殖民者，測試期間直接移除敵人。</summary>
        private static void RemoveHostiles()
        {
            if (Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null)
                return;
            foreach (Pawn pawn in Map.mapPawns.AllPawnsSpawned.Where(p => p.Faction != Faction.OfPlayer && p.HostileTo(Faction.OfPlayer)).ToList())
                RemovePawn(pawn);
        }

        private static void ClearArena()
        {
            // 小人閒著時會自己找事做並預約格子（例如躺下看星星），之後蓋在那一格的櫃子就會被當成有人要用
            foreach (Pawn pawn in Map.mapPawns.FreeColonistsSpawned.ToList())
            {
                foreach (IntVec3 cell in arena.Where(c => Map.reservationManager.ReservedBy(c, pawn)))
                    report.AppendLine("  清場前的預約：" + pawn + " " + cell + " " + pawn.CurJob);
                pawn.jobs.StopAll();
                Map.reservationManager.ReleaseAllClaimedBy(pawn);
            }
            foreach (IntVec3 cell in arena)
            {
                foreach (Thing thing in cell.GetThingList(Map).ToList())
                {
                    if (!(thing is Pawn) && !thing.Destroyed && thing.def.destroyable)
                        thing.Destroy();
                }
                foreach (Pawn animal in cell.GetThingList(Map).OfType<Pawn>().Where(p => p.Faction != Faction.OfPlayer).ToList())
                    RemovePawn(animal);
            }
            foreach (IntVec3 cell in arena)
            {
                foreach (Thing thing in cell.GetThingList(Map).Where(t => t.def.category == ThingCategory.Item || t.def.category == ThingCategory.Filth).ToList())
                {
                    if (!thing.Destroyed)
                        thing.Destroy();
                }
            }
        }

        private static void Setup()
        {
            Section("場地");
            Map map = Map;
            // 堆疊模組會改上限，測試用固定的數字才算得準
            bool pin = Environment.GetEnvironmentVariable("RIMENERGY_DEVTEST_NOPIN").NullOrEmpty();
            foreach (ThingDef def in !pin ? new ThingDef[0] : new[] { ThingDefOf.Steel, ThingDefOf.WoodLog, ThingDefOf.Plasteel, ThingDefOf.Gold, ThingDefOf.Uranium, ThingDefOf.Jade, ThingDefOf.Cloth })
                def.stackLimit = 75;
            ThingDefOf.Silver.stackLimit = 500;
            foreach (Thing thing in map.listerThings.AllThings.Where(t => t.stackCount > t.def.stackLimit).ToList())
                thing.stackCount = thing.def.stackLimit;
            CollectLog();
            logBeforeTest = logLines.Count;
            arena = CellRect.CenteredOn(map.Center, 22);
            origin = arena.Min;
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned.Where(p => p.Faction != Faction.OfPlayer).ToList())
                RemovePawn(pawn);
            ClearArena();
            foreach (IntVec3 cell in arena)
            {
                map.roofGrid.SetRoof(cell, null);
                map.terrainGrid.SetTerrain(cell, TerrainDefOf.Concrete);
                map.fogGrid.Unfog(cell);
            }
            foreach (Zone zone in map.zoneManager.AllZones.ToList())
                zone.Delete();
            // 場地外的物品設為禁止，避免小人跑去搬
            foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver).ToList())
                thing.SetForbidden(true, false);
            int i = 0;
            foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned.ToList())
            {
                Teleport(pawn, At(20 + i++, 20));
                foreach (WorkTypeDef work in DefDatabase<WorkTypeDef>.AllDefs)
                {
                    if (!pawn.WorkTypeIsDisabled(work))
                        pawn.workSettings.SetPriority(work, 0);
                }
            }
            // 隨機的殖民者可能剛好都不能搬運或裁縫，補一位什麼都能做的
            for (int tries = 0; tries < 50 && !map.mapPawns.FreeColonistsSpawned.Any(p => p.CombinedDisabledWorkTags == WorkTags.None); tries++)
            {
                Pawn pawn = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
                if (pawn.CombinedDisabledWorkTags == WorkTags.None)
                    GenSpawn.Spawn(pawn, At(26, 20), map);
            }
            foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned.ToList())
                AllowWork(pawn);
            report.AppendLine("  語言：" + LanguageDatabase.activeLanguage.folderName + "，控制器名稱：" + REDefOf.RWARE_DriveArray.label);
            Check("有能搬運的殖民者", !Colonist().WorkTypeIsDisabled(WorkTypeDefOf.Hauling));
            Check("有殖民者", map.mapPawns.FreeColonistsSpawnedCount >= 2, map.mapPawns.FreeColonistsSpawnedCount);
        }

        private static void Teleport(Pawn pawn, IntVec3 cell)
        {
            pawn.jobs?.StopAll();
            pawn.Position = cell;
            pawn.Notify_Teleported();
        }

        private static void AllowWork(Pawn pawn, params WorkTypeDef[] works)
        {
            foreach (WorkTypeDef work in DefDatabase<WorkTypeDef>.AllDefs)
            {
                if (!pawn.WorkTypeIsDisabled(work))
                    pawn.workSettings.SetPriority(work, works.Contains(work) ? 1 : 0);
            }
        }

        private static ThingDef Def(string name) => ThingDef.Named(name);

        private static T Build<T>(string defName, IntVec3 cell, Rot4? rot = null, ThingDef stuff = null) where T : Thing
        {
            return (T)Build(Def(defName), cell, rot, stuff);
        }

        private static Thing Build(ThingDef def, IntVec3 cell, Rot4? rot = null, ThingDef stuff = null)
        {
            Thing thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff ?? ThingDefOf.Steel : null);
            thing.SetFactionDirect(Faction.OfPlayer);
            return GenSpawn.Spawn(thing, cell, Map, rot ?? (def.rotatable ? Rot4.South : Rot4.North));
        }

        private static Building_WarehubStorage Cabinet(string kind, IntVec3 cell, Rot4? rot = null)
        {
            return Build<Building_WarehubStorage>("RimWarehub_" + kind, cell, rot);
        }

        private static Thing Make(ThingDef def, int count = 1, ThingDef stuff = null)
        {
            Thing thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff ?? GenStuff.DefaultStuffFor(def) : null);
            thing.stackCount = count;
            return thing;
        }

        private static Thing Put(ThingDef def, int count, IntVec3 cell, ThingDef stuff = null)
        {
            Thing thing = GenSpawn.Spawn(Make(def, count, stuff), cell, Map);
            thing.SetForbidden(false, false);
            return thing;
        }

        private static int CountOnMap(ThingDef def)
        {
            return Map.listerThings.ThingsOfDef(def).Where(t => arena.Contains(t.Position)).Sum(t => t.stackCount);
        }

        private static int Held(Building_WarehubStorage storage, ThingDef def)
            => storage.StoredThings.Where(t => t.def == def).Sum(t => t.stackCount);

        private static Pawn Colonist(int index = 0) => Map.mapPawns.FreeColonistsSpawned
            .OrderBy(p => p.WorkTypeIsDisabled(WorkTypeDefOf.Hauling) ? 1 : 0).ThenBy(p => p.thingIDNumber).ElementAt(index);
    }
}
