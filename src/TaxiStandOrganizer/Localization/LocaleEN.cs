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
            { _setting.GetOptionGroupLocaleID(Setting.PressureGroup), "Hotspot overload protection" },
            { _setting.GetOptionGroupLocaleID(Setting.DiagnosticsGroup), "Diagnostics" },

            { _setting.GetOptionLabelLocaleID(nameof(Setting.Enabled)), "Enable Taxi Stand Organizer" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.Enabled)), "Master switch. Before uninstalling, turn this off and run unpaused through at least one full taxi-stand update so lane and fee cleanup completes and vanilla can recompute stand demand." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.PreferTaxiStands)), "Block curb pickup near stands" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.PreferTaxiStands)), "Prevents curbside taxi pickup paths inside the stand catchment while leaving taxi-stand boarding available. Citizens may choose the stand or another mode." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.PickupRadiusMeters)), "Taxi stand catchment (metres)" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.PickupRadiusMeters)), "Citizens this close to any taxi stand cannot create a curbside taxi pickup." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.CancelPendingCurbCalls)), "Re-plan unassigned curb calls" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.CancelPendingCurbCalls)), "Safely re-plans a citizen if the game has marked a curb pickup but no taxi request has been assigned yet. Assigned taxis are never interrupted." },

            { _setting.GetOptionLabelLocaleID(nameof(Setting.QueuePressureEnabled)), "Reduce demand at overloaded stands" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.QueuePressureEnabled)), "Temporarily increases the stand's starting fare as its passenger queue grows, encouraging other transport choices at busy hubs. Riders may pay the higher fare while it is active." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.StandSupplyLimitEnabled)), "Experimental stand-demand gate" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.StandSupplyLimitEnabled)), "Off by default. Clears a stand-demand flag at the configured logical count. Downstream dispatch and traffic effects are unproven and require private in-game testing." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.MaximumManagedTaxisPerStand)), "Managed taxis per stand" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.MaximumManagedTaxisPerStand)), "Logical count at which the experiment clears the stand-demand flag. This is not physical berth capacity and does not create a holding area." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.SoftQueueLimit)), "Soft passenger limit" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.SoftQueueLimit)), "The queue length at which overload protection starts." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.HardQueueLimit)), "Full-pressure passenger limit" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.HardQueueLimit)), "The queue length at which the maximum temporary price signal is applied." },
            { _setting.GetOptionLabelLocaleID(nameof(Setting.MaximumCrowdingMarkupPercent)), "Maximum crowding signal" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.MaximumCrowdingMarkupPercent)), "Maximum temporary percentage added to the stand's starting fare. The original fare is restored when the queue clears." },

            { _setting.GetOptionLabelLocaleID(nameof(Setting.DiagnosticLogging)), "Detailed logging" },
            { _setting.GetOptionDescLocaleID(nameof(Setting.DiagnosticLogging)), "Writes counts of protected lanes, re-planned calls, cleared stand-demand flags, and adjusted fares to the game log." },
        };
    }

    public void Unload()
    {
    }
}
