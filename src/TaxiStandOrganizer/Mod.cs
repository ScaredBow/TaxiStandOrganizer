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

        var defaults = new Setting(this);
        defaults.SetDefaults();
        // ModSetting records the most recently constructed instance for its
        // settings ID. Construct the live instance last so that registry does
        // not retain the defaults-only object.
        var settings = new Setting(this);
        settings.SetDefaults();
        TryLoadSettings(settings, defaults);
        Settings = settings;

        TryAddLocale("en-US", new LocaleEN(settings));
        TryRegisterOptions(settings);

        // Exact 1.6 system order places ResourceAvailabilitySystem before
        // ResidentAISystem. Bracket resident AI with one registration per
        // custom system so catchment membership is fresh before both path
        // selection and the post-AI empty-request handoff.
        updateSystem.UpdateBefore<CurbsidePickupSuppressionSystem, ResidentAISystem>(
            SystemUpdatePhase.GameSimulation);
        updateSystem.UpdateAfter<PendingCurbRideCancellationSystem, ResidentAISystem>(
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
            TryUnregisterOptions(Settings);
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
        try
        {
            var localizationManager = GameManager.instance?.localizationManager;
            if (localizationManager is null)
            {
                Log.Warn($"Localization manager unavailable; could not add {localeId} strings.");
                return;
            }

            localizationManager.AddSource(localeId, source);
        }
        catch (System.Exception exception)
        {
            // Simulation protection must remain available even if the options
            // UI cannot display localized labels on this launch.
            Log.Warn(exception, $"Could not add {localeId} localization strings.");
        }
    }

    private static void TryLoadSettings(Setting settings, Setting defaults)
    {
        try
        {
            AssetDatabase.global.LoadSettings(
                SettingsKey,
                settings,
                defaults);
            if (settings.NormalizeLoadedValues())
            {
                Log.Warn("Saved numeric settings were outside supported bounds and were normalized for this launch.");
            }
        }
        catch (System.Exception exception)
        {
            // A failed read may have populated only part of the object. Reset
            // the live instance so a corrupt/unavailable settings asset
            // cannot leave a partially loaded policy behind.
            settings.SetDefaults();
            Log.Warn(exception, "Could not load saved settings; using safe defaults for this launch.");
        }
    }

    private static void TryRegisterOptions(Setting settings)
    {
        try
        {
            settings.RegisterInOptionsUI();
        }
        catch (System.Exception exception)
        {
            Log.Warn(exception, "Could not register the options UI; simulation settings remain active.");
        }
    }

    private static void TryUnregisterOptions(Setting settings)
    {
        try
        {
            settings.UnregisterInOptionsUI();
        }
        catch (System.Exception exception)
        {
            Log.Warn(exception, "Could not unregister the options UI during disposal.");
        }
    }
}
