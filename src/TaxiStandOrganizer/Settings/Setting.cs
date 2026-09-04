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
    public bool StandAdmissionEnabled { get; set; }

    [SettingsUISlider(
        min = TaxiStandAdmissionPolicy.MinimumManagedTaxiLimit,
        max = TaxiStandAdmissionPolicy.MaximumManagedTaxiLimit,
        step = 1,
        scalarMultiplier = 1,
        unit = Unit.kInteger)]
    [SettingsUISection(MainSection, PressureGroup)]
    public int MaximumManagedTaxisPerStand { get; set; }

    [SettingsUISlider(
        min = TaxiStandPolicy.MinimumSoftQueueLimit,
        max = TaxiStandPolicy.MaximumSoftQueueLimit,
        step = 1,
        scalarMultiplier = 1,
        unit = Unit.kInteger)]
    [SettingsUISection(MainSection, PressureGroup)]
    public int SoftQueueLimit { get; set; }

    [SettingsUISlider(
        min = TaxiStandPolicy.MinimumHardQueueLimit,
        max = TaxiStandPolicy.MaximumHardQueueLimit,
        step = 1,
        scalarMultiplier = 1,
        unit = Unit.kInteger)]
    [SettingsUISection(MainSection, PressureGroup)]
    public int HardQueueLimit { get; set; }

    [SettingsUISlider(
        min = TaxiStandPolicy.MinimumCrowdingMarkupPercent,
        max = TaxiStandPolicy.MaximumCrowdingMarkupPercent,
        step = 25,
        scalarMultiplier = 1,
        unit = Unit.kPercentage)]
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

        // Both hotspot signals remain opt-in until exact 1.6.0f1 ordering,
        // passenger response, and terminal behavior pass the official-
        // toolchain and copied-save acceptance gates.
        QueuePressureEnabled = false;
        StandAdmissionEnabled = false;
        MaximumManagedTaxisPerStand = 4;
        SoftQueueLimit = 12;
        HardQueueLimit = 30;
        MaximumCrowdingMarkupPercent = 150;

        DiagnosticLogging = false;
    }

    /// <summary>
    /// Applies the options UI's numeric invariants after deserialization. A
    /// hand-edited, truncated, or version-skewed settings asset must not drive
    /// unbounded simulation values.
    /// </summary>
    public bool NormalizeLoadedValues()
    {
        TaxiStandNumericSettings normalized = TaxiStandPolicy.NormalizeNumericSettings(
            PickupRadiusMeters,
            MaximumManagedTaxisPerStand,
            SoftQueueLimit,
            HardQueueLimit,
            MaximumCrowdingMarkupPercent);

        bool changed = PickupRadiusMeters != normalized.PickupRadiusMeters
            || MaximumManagedTaxisPerStand != normalized.MaximumManagedTaxisPerStand
            || SoftQueueLimit != normalized.SoftQueueLimit
            || HardQueueLimit != normalized.HardQueueLimit
            || MaximumCrowdingMarkupPercent != normalized.MaximumCrowdingMarkupPercent;

        PickupRadiusMeters = normalized.PickupRadiusMeters;
        MaximumManagedTaxisPerStand = normalized.MaximumManagedTaxisPerStand;
        SoftQueueLimit = normalized.SoftQueueLimit;
        HardQueueLimit = normalized.HardQueueLimit;
        MaximumCrowdingMarkupPercent = normalized.MaximumCrowdingMarkupPercent;
        return changed;
    }
}
