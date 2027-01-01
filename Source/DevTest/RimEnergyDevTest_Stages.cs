using Verse;

namespace RimWarehub.AppliedRimEnergy.DevTest
{
    public partial class RimEnergyDevTest
    {
        private const string SaveName = "RimEnergyDevTest";

        private static void RunStage()
        {
            RemoveHostiles();
            switch (stage)
            {
                case 0:
                    Setup();
                    BoostTestPower();
                    TestDefs();
                    TestNetwork();
                    TestUnits();
                    TestDepositOrder();
                    TestBuses();
                    TestTrade();
                    TestVisitorTrade();
                    TestPodAndResearch();
                    TestIncubator();
                    TestHub();
                    BeginPawnCases();
                    Next(1);
                    break;
                case 1:
                    if (!RunPawnCases())
                        break;
                    TestFetchRules();
                    SetupSave();
                    StartFetchBeforeSave();
                    Next(2);
                    GameDataSaveLoader.SaveGame(SaveName);
                    GameDataSaveLoader.LoadGame(SaveName);
                    break;
                case 2:
                    if (Find.TickManager.TicksGame == 0 || LongEventHandler.AnyEventNowOrWaiting)
                        return;
                    VerifyLoaded();
                    TestSecondMap();
                    Finish();
                    break;
            }
        }
    }
}
