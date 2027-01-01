using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>Rymtus 補給艙墜落：晶核 1、瑕疵晶體、夠蓋一台催生器還有剩的無暇晶體。</summary>
    public class IncidentWorker_RymtusPod : IncidentWorker
    {
        internal static List<Thing> Contents()
        {
            int needed = 30;
            foreach (ThingDefCountClass cost in REDefOf.RWARE_CrystalIncubator.costList)
            {
                if (cost.thingDef == REDefOf.RWARE_RymtusFlawless)
                    needed = cost.count;
            }
            return new List<Thing>
            {
                Make(REDefOf.RWARE_RymtusCore, 1),
                Make(REDefOf.RWARE_RymtusFlawed, Rand.RangeInclusive(10, 30)),
                Make(REDefOf.RWARE_RymtusFlawless, needed + Rand.RangeInclusive(5, 20))
            };
        }

        private static Thing Make(ThingDef def, int count)
        {
            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = count;
            return thing;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            var map = (Map)parms.target;
            IntVec3 cell = DropCellFinder.RandomDropSpot(map);
            DropPodUtility.DropThingsNear(cell, map, Contents(), 110, canInstaDropDuringInit: false, leaveSlag: true);
            SendStandardLetter(def.letterLabel, def.letterText, def.letterDef, parms, new TargetInfo(cell, map));
            return true;
        }
    }

    /// <summary>第一個研究完成時送一次補給艙，同一個存檔只送一次。</summary>
    public class GameComponent_RymtusPod : GameComponent
    {
        private bool sent;
        private int nextTry;

        public static GameComponent_RymtusPod Instance { get; private set; }

        public bool Sent => sent;

        public GameComponent_RymtusPod(Game game)
        {
            Instance = this;
        }

        public bool TrySend()
        {
            if (sent || !REDefOf.RWARE_Research_AppliedRimEnergy.IsFinished)
                return false;
            Map map = Find.AnyPlayerHomeMap;
            nextTry = Find.TickManager.TicksGame + GenDate.TicksPerDay;
            if (map == null)
                return false;
            sent = REDefOf.RWARE_RymtusPodCrash.Worker.TryExecute(new IncidentParms { target = map, forced = true });
            return sent;
        }

        public override void GameComponentTick()
        {
            // 開局就研究好了，或上次送不出去
            if (!sent && Find.TickManager.TicksGame % 60 == 0 && Find.TickManager.TicksGame >= nextTry && REDefOf.RWARE_Research_AppliedRimEnergy.IsFinished)
                TrySend();
        }

        internal void ResetForTest()
        {
            sent = false;
            nextTry = 0;
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref sent, "rwareRymtusPodSent");
            Scribe_Values.Look(ref nextTry, "rwareRymtusPodNextTry");
        }
    }

    [HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.FinishProject))]
    internal static class Patch_ResearchManager_FinishProject
    {
        private static void Postfix(ResearchProjectDef proj)
        {
            if (proj == REDefOf.RWARE_Research_AppliedRimEnergy && Current.ProgramState == ProgramState.Playing)
                GameComponent_RymtusPod.Instance?.TrySend();
        }
    }
}
