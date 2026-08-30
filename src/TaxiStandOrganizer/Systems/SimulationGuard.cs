using Game;
using Game.SceneFlow;

namespace TaxiStandOrganizer.Systems;

internal static class SimulationGuard
{
    public static bool IsGameReady()
    {
        GameManager? manager = GameManager.instance;
        return manager is not null
            && manager.gameMode == GameMode.Game
            && !manager.isGameLoading;
    }
}

