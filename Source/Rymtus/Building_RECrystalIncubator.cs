using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    public enum REIncubatorState
    {
        Empty,
        Growing,
        Grown,
        NoPower,
        Outdoors,
        TooHot,
        NoCatalyst
    }

    /// <summary>
    /// 晶體催生器：原胚或瑕疵晶體 1:1 長成無暇晶體。要在室內、有電、有中性胺；溫度只影響速度，不會壞。
    /// </summary>
    [StaticConstructorOnStartup]
    public class Building_RECrystalIncubator : Building
    {
        public const int Capacity = 20;
        public const int BaseGrowTicks = 300000;
        public const float CoreChance = 0.005f;
        /// <summary>每單位催化劑能用的時間。</summary>
        public const int TicksPerCatalyst = 15 * GenDate.TicksPerDay;
        private const int Interval = 60;

        private static readonly SimpleCurve SpeedCurve = new SimpleCurve
        {
            new CurvePoint(-5f, 2f),
            new CurvePoint(10f, 1f),
            new CurvePoint(25f, 0.5f)
        };

        private static readonly Vector2 BarSize = new Vector2(0.55f, 0.1f);
        private static readonly Color BarStart = new Color(0.35f, 0.25f, 0.5f);
        private static readonly Color BarEnd = new Color(0.8f, 0.6f, 1f);
        private static readonly Material BarUnfilledMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.3f, 0.3f, 0.3f));

        private int embryos;
        private int flawed;
        private float progress;
        private bool acceptEmbryo = true;
        private bool acceptFlawed;
        private REIncubatorState state;
        private CompPowerTrader power;
        private CompRefuelable catalyst;

        public int EmbryoCount => embryos;
        public int FlawedCount => flawed;
        public int Count => embryos + flawed;
        public bool Grown => Count > 0 && progress >= 1f;
        public int SpaceLeft => Grown ? 0 : Capacity - Count;

        public float Progress
        {
            get => progress;
            set => progress = Mathf.Clamp01(value);
        }

        public REIncubatorState State => state;

        public CompRefuelable Catalyst => catalyst ??= GetComp<CompRefuelable>();

        private CompPowerTrader Power => power ??= GetComp<CompPowerTrader>();

        public bool AcceptEmbryo
        {
            get => acceptEmbryo;
            set => acceptEmbryo = value;
        }

        public bool AcceptFlawed
        {
            get => acceptFlawed;
            set => acceptFlawed = value;
        }

        public bool Accepts(ThingDef def)
            => SpaceLeft > 0 && (def == REDefOf.RWARE_RymtusEmbryo && acceptEmbryo || def == REDefOf.RWARE_RymtusFlawed && acceptFlawed);

        /// <summary>溫度對應的生長速度：-5°C 以下 200%、10°C 100%、25°C 50%，高於 25°C 停擺。</summary>
        public static float SpeedAt(float temperature) => temperature > 25f ? 0f : SpeedCurve.Evaluate(temperature);

        public bool Indoors
        {
            get
            {
                Room room = Spawned ? Position.GetRoom(Map) : null;
                return room != null && !room.UsesOutdoorTemperature;
            }
        }

        internal REIncubatorState Evaluate()
        {
            if (Count <= 0)
                return REIncubatorState.Empty;
            if (Grown)
                return REIncubatorState.Grown;
            if (Power != null && !Power.PowerOn)
                return REIncubatorState.NoPower;
            if (!Indoors)
                return REIncubatorState.Outdoors;
            if (SpeedAt(AmbientTemperature) <= 0f)
                return REIncubatorState.TooHot;
            return Catalyst != null && !Catalyst.HasFuel ? REIncubatorState.NoCatalyst : REIncubatorState.Growing;
        }

        protected override void Tick()
        {
            base.Tick();
            if (Spawned && this.IsHashIntervalTick(Interval))
                Grow(Interval);
        }

        internal void Grow(int ticks)
        {
            state = Evaluate();
            if (state != REIncubatorState.Growing)
                return;
            Progress += ticks * SpeedAt(AmbientTemperature) / BaseGrowTicks;
            // 每 tick 的量太小，浮點數會吃掉，所以一次扣一段時間的
            Catalyst?.ConsumeFuel((float)ticks / TicksPerCatalyst);
            if (Grown)
                state = REIncubatorState.Grown;
        }

        /// <summary>裝入原料，回傳用掉的數量。補料時進度依數量加權平均。</summary>
        public int Add(ThingDef def, int count)
        {
            bool embryo = def == REDefOf.RWARE_RymtusEmbryo;
            if (!embryo && def != REDefOf.RWARE_RymtusFlawed)
                return 0;
            int added = Mathf.Min(count, SpaceLeft);
            if (added <= 0)
                return 0;
            Progress = GenMath.WeightedAverage(0f, added, progress, Count);
            if (embryo)
                embryos += added;
            else
                flawed += added;
            state = Evaluate();
            return added;
        }

        public int Add(Thing thing)
        {
            int added = Add(thing.def, thing.stackCount);
            if (added > 0)
                thing.SplitOff(added).Destroy();
            return added;
        }

        /// <summary>採收：1:1 的無暇晶體，0.5% 機率多一個晶核。</summary>
        public List<Thing> Harvest(bool? core = null)
        {
            var result = new List<Thing>();
            if (!Grown)
                return result;
            result.Add(Stack(REDefOf.RWARE_RymtusFlawless, Count));
            if (core ?? Rand.Chance(CoreChance))
                result.Add(ThingMaker.MakeThing(REDefOf.RWARE_RymtusCore));
            Clear();
            return result;
        }

        private void Clear()
        {
            embryos = 0;
            flawed = 0;
            progress = 0f;
            state = REIncubatorState.Empty;
        }

        private static Thing Stack(ThingDef def, int count)
        {
            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = count;
            return thing;
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            // 搬移（拆成小件）時內容留著；拆除或摧毀時掉出來
            if (mode != DestroyMode.Vanish && mode != DestroyMode.WillReplace && Count > 0)
            {
                Map map = Map;
                IntVec3 position = Position;
                List<Thing> drops = Grown ? Harvest(false) : new List<Thing>();
                if (embryos > 0)
                    drops.Add(Stack(REDefOf.RWARE_RymtusEmbryo, embryos));
                if (flawed > 0)
                    drops.Add(Stack(REDefOf.RWARE_RymtusFlawed, flawed));
                Clear();
                base.DeSpawn(mode);
                foreach (Thing drop in drops)
                    GenPlace.TryPlaceThing(drop, position, map, ThingPlaceMode.Near);
                return;
            }
            base.DeSpawn(mode);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref embryos, "rwareEmbryos");
            Scribe_Values.Look(ref flawed, "rwareFlawed");
            Scribe_Values.Look(ref progress, "rwareProgress");
            Scribe_Values.Look(ref acceptEmbryo, "rwareAcceptEmbryo", true);
            Scribe_Values.Look(ref acceptFlawed, "rwareAcceptFlawed");
            Scribe_Values.Look(ref state, "rwareState");
        }

        // ───────── 顯示 ─────────

        private string StateLine()
        {
            switch (state)
            {
                case REIncubatorState.Grown:
                    return "RWARE_IncubatorGrown".Translate();
                case REIncubatorState.NoPower:
                    return "RWARE_IncubatorPaused".Translate("RWARE_IncubatorNoPower".Translate());
                case REIncubatorState.Outdoors:
                    return "RWARE_IncubatorPaused".Translate("RWARE_IncubatorOutdoors".Translate());
                case REIncubatorState.TooHot:
                    return "RWARE_IncubatorPaused".Translate("RWARE_IncubatorTooHot".Translate());
                case REIncubatorState.NoCatalyst:
                    return "RWARE_IncubatorPaused".Translate("RWARE_IncubatorNoCatalyst".Translate());
                case REIncubatorState.Growing:
                    float speed = SpeedAt(AmbientTemperature);
                    int left = speed <= 0f ? 0 : Mathf.RoundToInt((1f - progress) * BaseGrowTicks / speed);
                    return "RWARE_IncubatorSpeed".Translate(speed.ToStringPercent(), left.ToStringTicksToPeriod());
                default:
                    return null;
            }
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder(base.GetInspectString());
            sb.AppendInNewLine("RWARE_IncubatorContents".Translate(Count, Capacity, embryos, flawed));
            if (!Spawned)
                return sb.ToString();
            if (Count > 0 && !Grown)
                sb.AppendInNewLine("RWARE_IncubatorProgress".Translate(progress.ToStringPercent()));
            string line = StateLine();
            if (line != null)
                sb.AppendInNewLine(line);
            sb.AppendInNewLine("Temperature".Translate() + ": " + AmbientTemperature.ToStringTemperature("F0"));
            sb.AppendInNewLine("RWARE_IncubatorIdeal".Translate((-5f).ToStringTemperature("F0"), 25f.ToStringTemperature("F0")));
            return sb.ToString();
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            if (Count <= 0)
                return;
            Vector3 center = drawLoc;
            center.y += 0.03658537f;
            center.z -= 0.34f;
            GenDraw.DrawFillableBar(new GenDraw.FillableBarRequest
            {
                center = center,
                size = BarSize,
                fillPercent = (float)Count / Capacity,
                filledMat = SolidColorMaterials.SimpleSolidColorMaterial(Color.Lerp(BarStart, BarEnd, Mathf.Round(progress * 20f) / 20f)),
                unfilledMat = BarUnfilledMat,
                margin = 0.08f,
                rotation = Rot4.North
            });
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
                yield return gizmo;
            if (Faction != Faction.OfPlayer)
                yield break;
            yield return new Command_Toggle
            {
                defaultLabel = "RWARE_AcceptEmbryo".Translate(),
                defaultDesc = "RWARE_AcceptEmbryoDesc".Translate(),
                icon = REDefOf.RWARE_RymtusEmbryo.uiIcon,
                isActive = () => acceptEmbryo,
                toggleAction = () => acceptEmbryo = !acceptEmbryo
            };
            yield return new Command_Toggle
            {
                defaultLabel = "RWARE_AcceptFlawed".Translate(),
                defaultDesc = "RWARE_AcceptFlawedDesc".Translate(),
                icon = REDefOf.RWARE_RymtusFlawed.uiIcon,
                isActive = () => acceptFlawed,
                toggleAction = () => acceptFlawed = !acceptFlawed
            };
            if (!DebugSettings.ShowDevGizmos)
                yield break;
            yield return new Command_Action { defaultLabel = "DEV: Fill", action = () => Add(REDefOf.RWARE_RymtusEmbryo, Capacity) };
            yield return new Command_Action { defaultLabel = "DEV: Set progress to 1", action = () => Progress = 1f };
        }
    }
}
