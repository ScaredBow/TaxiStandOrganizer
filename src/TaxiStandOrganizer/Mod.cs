using Colossal;
using Colossal.IO.AssetDatabase;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.SceneFlow;
using Game.Simulation;
using TaxiStandOrganizer.Localization;
using TaxiStandOrganizer.Settings;
using TaxiStandOrganizer.Systems;
using Unity.Entities;

namespace TaxiStandOrganizer;

public sealed class Mod : IMod
{
    public const string Name = "Taxi Stand Organizer";
    public const string Version = "0.1.0";
    private const string SettingsKey = "TaxiStandOrganizer";

    public static readonly ILog Log = LogManager
        .GetLogger(SettingsKey)
        .SetShowsErrorsInUI(false);

    public static Setting? Settings { get; private set; }

    public void OnLoad(UpdateSystem updateSystem)
    {
        Log.Info($"Loading {Name} {Version}");

        var settings = new Setting(this);
        AssetDatabase.global.LoadSettings(SettingsKey, settings, new Setting(this));
        Settings = settings;

        TryAddLocale("en-US", new LocaleEN(settings));
        settings.RegisterInOptionsUI();

        updateSystem.UpdateAfter<CurbsidePickupSuppressionSystem, ResourceAvailabilitySystem>(
            SystemUpdatePhase.GameSimulation);
        updateSystem.UpdateAfter<PendingCurbRideCancellationSystem, ResidentAISystem>(
            SystemUpdatePhase.GameSimulation);
        updateSystem.UpdateBefore<PendingCurbRideCancellationSystem, RideNeederSystem>(
            SystemUpdatePhase.GameSimulation);
        updateSystem.UpdateAfter<TaxiStandSupplyCapSystem, TaxiStandSystem>(
            SystemUpdatePhase.GameSimulation);
        updateSystem.UpdateAfter<TaxiStandQueuePressureSystem, TaxiStandSystem>(
            SystemUpdatePhase.GameSimulation);

        Log.Info($"{Name} initialized.");
    }

    public void OnDispose()
    {
        Log.Info($"Disposing {Name}");

        TryRestoreCurbState();
        TryReleaseStandDemandOwnership();
        TryRestoreStandFees();

        if (Settings is not null)
        {
            Settings.UnregisterInOptionsUI();
            Settings = null;
        }
    }

    private static void TryRestoreCurbState()
    {
        try
        {
            World? world = World.DefaultGameObjectInjectionWorld;
            world?.GetExistingSystemManaged<CurbsidePickupSuppressionSystem>()?.RestoreModifiedLanes();
        }
        catch (System.Exception exception)
        {
            // The game world may already be tearing down. Vanilla will rebuild
            // taxi availability on the next loaded simulation; log the detail
            // without preventing normal mod disposal.
            Log.Warn(exception, "Could not restore every curb lane during unload.");
        }
    }

    private static void TryRestoreStandFees()
    {
        try
        {
            World? world = World.DefaultGameObjectInjectionWorld;
            world?.GetExistingSystemManaged<TaxiStandQueuePressureSystem>()?.RestoreAllFees();
        }
        catch (System.Exception exception)
        {
            // This is deliberately separate from curb restoration so one
            // malformed/stale entity cannot prevent the other cleanup path.
            Log.Warn(exception, "Could not restore every taxi-stand fee during unload.");
        }
    }

    private static void TryReleaseStandDemandOwnership()
    {
        try
        {
            World? world = World.DefaultGameObjectInjectionWorld;
            world?.GetExistingSystemManaged<TaxiStandSupplyCapSystem>()?.ReleaseAllDemandOwnership();
        }
        catch (System.Exception exception)
        {
            Log.Warn(exception, "Could not release every taxi-stand demand marker during unload.");
        }
    }

    private static void TryAddLocale(string localeId, IDictionarySource source)
    {
        var localizationManager = GameManager.instance?.localizationManager;
        if (localizationManager is null)
        {
            Log.Warn($"Localization manager unavailable; could not add {localeId} strings.");
            return;
        }

        localizationManager.AddSource(localeId, source);
    }
}
