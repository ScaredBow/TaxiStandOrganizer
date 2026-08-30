using Colossal.IO.AssetDatabase;
using Game.Modding;
using Game.Settings;
using Game.UI;
using TaxiStandOrganizer.Policy;

namespace TaxiStandOrganizer.Settings;

[FileLocation("ModsSettings/TaxiStandOrganizer/TaxiStandOrganizer")]
[SettingsUIGroupOrder(BehaviourGroup, PressureGroup, DiagnosticsGroup)]
[SettingsUIShowGroupName(BehaviourGroup, PressureGroup, DiagnosticsGroup)]
public sealed class Setting : ModSetting
{
    public const string MainSection = "Main";
    public const string BehaviourGroup = "StandBehaviour";
    public const string PressureGroup = "PressureRelief";
    public const string DiagnosticsGroup = "Diagnostics";

    public Setting(IMod mod) : base(mod)
    {
    }

    [SettingsUISection(MainSection, BehaviourGroup)]
    public bool Enabled { get; set; }

    [SettingsUISection(MainSection, BehaviourGroup)]
    public bool PreferTaxiStands { get; set; }

    [SettingsUISlider(
        min = TaxiStandPolicy.MinimumPickupRadiusMeters,
        max = TaxiStandPolicy.MaximumPickupRadiusMeters,
        step = 25,
        scalarMultiplier = 1,
        unit = Unit.kInteger)]
    [SettingsUISection(MainSection, BehaviourGroup)]
    public int PickupRadiusMeters { get; set; }

    [SettingsUISection(MainSection, BehaviourGroup)]
    public bool CancelPendingCurbCalls { get; set; }

    [SettingsUISection(MainSection, PressureGroup)]
    public bool QueuePressureEnabled { get; set; }

    [SettingsUISection(MainSection, PressureGroup)]
    public bool StandSupplyLimitEnabled { get; set; }

    [SettingsUISlider(
        min = TaxiStandSupplyPolicy.MinimumManagedTaxiLimit,
        max = TaxiStandSupplyPolicy.MaximumManagedTaxiLimit,
        step = 1,
        scalarMultiplier = 1,
        unit = Unit.kInteger)]
    [SettingsUISection(MainSection, PressureGroup)]
    public int MaximumManagedTaxisPerStand { get; set; }

    [SettingsUISlider(min = 1, max = 100, step = 1, scalarMultiplier = 1, unit = Unit.kInteger)]
    [SettingsUISection(MainSection, PressureGroup)]
    public int SoftQueueLimit { get; set; }

    [SettingsUISlider(min = 2, max = 200, step = 1, scalarMultiplier = 1, unit = Unit.kInteger)]
    [SettingsUISection(MainSection, PressureGroup)]
    public int HardQueueLimit { get; set; }

    [SettingsUISlider(min = 0, max = 400, step = 25, scalarMultiplier = 1, unit = Unit.kPercentage)]
    [SettingsUISection(MainSection, PressureGroup)]
    public int MaximumCrowdingMarkupPercent { get; set; }

    [SettingsUISection(MainSection, DiagnosticsGroup)]
    public bool DiagnosticLogging { get; set; }

    public override void SetDefaults()
    {
        Enabled = true;
        PreferTaxiStands = true;
        PickupRadiusMeters = 200;
        CancelPendingCurbCalls = true;

        QueuePressureEnabled = true;
        // Opt-in until exact 1.6.0f1 ordering and terminal behavior pass the
        // official-toolchain and copied-save acceptance gates.
        StandSupplyLimitEnabled = false;
        MaximumManagedTaxisPerStand = 4;
        SoftQueueLimit = 12;
        HardQueueLimit = 30;
        MaximumCrowdingMarkupPercent = 150;

        DiagnosticLogging = false;
    }
}
