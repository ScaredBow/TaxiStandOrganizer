using System.Collections.Generic;
using Colossal;
using TaxiStandOrganizer.Settings;

namespace TaxiStandOrganizer.Localization;

public sealed class LocaleEN : IDictionarySource
{
    private readonly Setting _setting;

    public LocaleEN(Setting setting)
    {
        _setting = setting;
    }

    public IEnumerable<KeyValuePair<string, string>> ReadEntries(
        IList<IDictionaryEntryError> errors,
        Dictionary<string, int> indexCounts)
    {
        return new Dictionary<string, string>
        {
            { _setting.GetSettingsLocaleID(), Mod.Name },
            { _setting.GetOptionTabLocaleID(Setting.MainSection), "Main" },

            { _setting.GetOptionGroupLocaleID(Setting.BehaviourGroup), "Taxi stand behaviour" },
            { _setting.GetOptionGroupLocaleID(Setting.PressureGroup), "Experimental hotspot controls" },
            { _setting.GetOptionGroupLocaleID(Setting.DiagnosticsGroup), "Diagnostics" },

            { _setting.GetOptionLabelLocaleID(nameof(Setting.Enabled)), "Enable Taxi Stand Organizer" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.Enabled)), "Master switch. Before uninstalling, turn this off and run unpaused through at least one full taxi-dispatch cycle so lane and fee cleanup completes and any residual vanilla cooldown can clear." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.PreferTaxiStands)), "Block curb pickup near stands" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.PreferTaxiStands)), "Removes curb taxi boarding transitions from entire parking lanes whose curves touch an active passenger taxi-stop catchment. Exact stand boarding is not forced." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.PickupRadiusMeters)), "Taxi stand catchment (metres)" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.PickupRadiusMeters)), "A parking lane is protected along its full length when its curve comes within this distance of an active passenger taxi stop." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.CancelPendingCurbCalls)), "Request re-plan for safe unassigned calls" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.CancelPendingCurbCalls)), "For an unassigned ready path, removes the empty curb marker and asks vanilla to re-plan. Assigned, queued-for-transport, in-vehicle, pending, and stuck states are left untouched." },

            { _setting.GetOptionLabelLocaleID(nameof(Setting.QueuePressureEnabled)), "Experimental crowding price signal" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.QueuePressureEnabled)), "Off by default. Temporarily increases a crowded stand's starting fare. Passenger, fare, and traffic effects are unproven; riders may pay the higher fare while active." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.StandAdmissionEnabled)), "Experimental stand admission" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.StandAdmissionEnabled)), "Off by default. Defers only new stand dispatch while the validated logical taxi count is full. Existing taxis and routes are never changed." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.MaximumManagedTaxisPerStand)), "Managed taxis per stand" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.MaximumManagedTaxisPerStand)), "Logical count at which new stand dispatch is metered. This is not physical berth capacity and does not create a holding area." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.SoftQueueLimit)), "Soft passenger limit" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.SoftQueueLimit)), "The queue length at which overload protection starts." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.HardQueueLimit)), "Full-pressure passenger limit" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.HardQueueLimit)), "The queue length at which the maximum temporary price signal is applied." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.MaximumCrowdingMarkupPercent)), "Maximum crowding signal" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.MaximumCrowdingMarkupPercent)), "Maximum temporary percentage added to the stand's starting fare. The original fare is restored when the queue clears." },

            { _setting.GetOptionLabelLocaleID(nameof(Setting.DiagnosticLogging)), "Detailed logging" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.DiagnosticLogging)), "Writes counts of protected lanes, requested vanilla re-plans, held stand requests, bounded watchdog permits, and adjusted fares to the game log." },
        };
    }

    public void Unload()
    {
    }
}
