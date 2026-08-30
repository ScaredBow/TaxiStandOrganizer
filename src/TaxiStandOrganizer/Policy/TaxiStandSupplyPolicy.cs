using System;

namespace TaxiStandOrganizer.Policy;

public enum TaxiStandSupplyDecisionReason : byte
{
    None,
    FeatureDisabled,
    InvalidLimit,
    InvalidObservation,
    DemandNotRequested,
    BelowLimit,
    AtOrAboveLimit,
}

public readonly record struct TaxiStandSupplyObservation(
    bool FeatureEnabled,
    int MaximumManagedTaxis,
    int RouteVehicleCount,
    int DispatchedRequestCount,
    bool RequiresVehicles);

public readonly record struct TaxiStandSupplyDecision(
    bool ClearRequireVehicles,
    bool HasValidObservation,
    int ObservedManagedTaxis,
    TaxiStandSupplyDecisionReason Reason);

/// <summary>
/// Decides whether to stop a stand from requesting more taxis. This policy is
/// deliberately narrower than physical admission control: it counts only the
/// stand's vanilla-managed vehicle and dispatched-request buffers and never
/// redirects, stops, deletes, or otherwise mutates a taxi.
/// </summary>
public static class TaxiStandSupplyPolicy
{
    public const int MinimumManagedTaxiLimit = 1;
    public const int MaximumManagedTaxiLimit = 20;

    public static bool IsSupportedLimit(int limit)
    {
        return limit >= MinimumManagedTaxiLimit
            && limit <= MaximumManagedTaxiLimit;
    }

    public static TaxiStandSupplyDecision Evaluate(
        in TaxiStandSupplyObservation observation)
    {
        if (observation.RouteVehicleCount < 0
            || observation.DispatchedRequestCount < 0)
        {
            return Unknown(TaxiStandSupplyDecisionReason.InvalidObservation);
        }

        long observed = (long)observation.RouteVehicleCount
            + observation.DispatchedRequestCount;
        int saturatedObserved = observed >= int.MaxValue
            ? int.MaxValue
            : (int)observed;

        if (!observation.FeatureEnabled)
        {
            return Preserve(
                saturatedObserved,
                TaxiStandSupplyDecisionReason.FeatureDisabled);
        }

        if (!IsSupportedLimit(observation.MaximumManagedTaxis))
        {
            return Preserve(
                saturatedObserved,
                TaxiStandSupplyDecisionReason.InvalidLimit);
        }

        if (!observation.RequiresVehicles)
        {
            return new TaxiStandSupplyDecision(
                ClearRequireVehicles: false,
                HasValidObservation: true,
                saturatedObserved,
                TaxiStandSupplyDecisionReason.DemandNotRequested);
        }

        bool atOrAboveLimit = saturatedObserved >= observation.MaximumManagedTaxis;
        return new TaxiStandSupplyDecision(
            ClearRequireVehicles: atOrAboveLimit,
            HasValidObservation: true,
            saturatedObserved,
            atOrAboveLimit
                ? TaxiStandSupplyDecisionReason.AtOrAboveLimit
                : TaxiStandSupplyDecisionReason.BelowLimit);
    }

    private static TaxiStandSupplyDecision Preserve(
        int observedManagedTaxis,
        TaxiStandSupplyDecisionReason reason)
    {
        return new TaxiStandSupplyDecision(
            ClearRequireVehicles: false,
            HasValidObservation: true,
            observedManagedTaxis,
            reason);
    }

    private static TaxiStandSupplyDecision Unknown(
        TaxiStandSupplyDecisionReason reason)
    {
        return new TaxiStandSupplyDecision(
            ClearRequireVehicles: false,
            HasValidObservation: false,
            ObservedManagedTaxis: 0,
            reason);
    }
}
