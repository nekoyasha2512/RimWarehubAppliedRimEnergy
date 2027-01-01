using System;
using HarmonyLib;
using RimWarehub.API;
using RimWorld;
using Verse;

namespace RimWarehub.AppliedRimEnergy
{
    /// <summary>進入點：檢查本體版本、套用 Harmony 補丁、向本體登記擴充。</summary>
    public class RimEnergyMod : Mod
    {
        public const string HarmonyId = "MatchaNeko.RimWarehubAppliedRimEnergy";
        public const string LogPrefix = "[Applied RimEnergy] ";

        /// <summary>需要的本體 API 版本。</summary>
        public static readonly Version RequiredApi = new Version(1, 2);

        public static Harmony Harmony { get; private set; }

        public RimEnergyMod(ModContentPack content) : base(content)
        {
            if (RimWarehubAPI.Version < RequiredApi)
            {
                Log.Error(LogPrefix + "RimWarehub API " + RequiredApi + " or newer is required, found " + RimWarehubAPI.Version + ". The mod is disabled; please update RimWarehub.");
                return;
            }
            Harmony = new Harmony(HarmonyId);
            Harmony.PatchAll(typeof(RimEnergyMod).Assembly);
            RimWarehubAPI.RegisterNetworkMapProvider(REBridges.LentMaps);
            RimWarehubAPI.RegisterCrossMapTradeCondition(REWireless.HasActiveTransmitter);
        }
    }

    [DefOf]
    public static class REDefOf
    {
        public static ThingDef RWARE_StorageUnit_8x;
        public static ThingDef RWARE_DriveArray;
        public static ThingDef RWARE_SyncCard;
        public static ThingDef RWARE_WirelessTerminal;
        public static ThingDef RWARE_RymtusCore;
        public static ThingDef RWARE_RymtusFlawed;
        public static ThingDef RWARE_RymtusEmbryo;
        public static ThingDef RWARE_RymtusFlawless;
        public static ThingDef RWARE_CrystalIncubator;
        public static ThingDef RWARE_ComponentBench;
        public static ThingDef RWARE_SupplyHub;

        public static JobDef RWARE_InsertStorageUnit;
        public static JobDef RWARE_InsertSyncCard;
        public static JobDef RWARE_BindWireless;
        public static JobDef RWARE_FetchToInventory;
        public static JobDef RWARE_FetchToHands;
        public static JobDef RWARE_FetchToIngest;
        public static JobDef RWARE_FetchToRefuel;
        public static JobDef RWARE_FetchToFeedBaby;
        public static JobDef RWARE_FetchToWear;
        public static JobDef RWARE_FetchToReload;
        public static JobDef RWARE_FetchToTransporter;
        public static JobDef RWARE_FetchToCaravan;
        public static JobDef RWARE_FillIncubator;
        public static JobDef RWARE_HarvestIncubator;

        public static WorkGiverDef RWARE_FillIncubatorWork;
        public static ApparelLayerDef RWARE_Device;
        public static BillStoreModeDef RWARE_StoreInNetwork;
        public static IncidentDef RWARE_RymtusPodCrash;
        public static ResearchProjectDef RWARE_Research_AppliedRimEnergy;

        static REDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(REDefOf));
        }
    }

    /// <summary>每場遊戲一份的雜項狀態。</summary>
    public class GameComponent_RimEnergy : GameComponent
    {
        private int nextLinkId = 1;

        public static GameComponent_RimEnergy Instance { get; private set; }

        public GameComponent_RimEnergy(Game game)
        {
            Instance = this;
            RENetworks.Reset();
            REDigital.Reset();
            REFetch.Reset();
            REWireless.Reset();
        }

        public int NewLinkId() => nextLinkId++;

        public override void GameComponentTick()
        {
            RENetworks.Tick();
            if (Find.TickManager.TicksGame % 60 == 0)
                NoStackDefs.Enforce();
        }

        public override void StartedNewGame()
        {
            REWireless.ClearFromAllOutfits();
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref nextLinkId, "rwareNextLinkId", 1);
        }
    }
}
