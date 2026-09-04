namespace TaxiStandOrganizer.Policy;

/// <summary>
/// The only mutations an admission adapter may make at a taxi dispatcher
/// opportunity. Preserve and WatchdogPermit both leave the request untouched;
/// Hold authorizes a one-tick cooldown; Reset clears only transient mod state.
/// </summary>
public enum TaxiStandAdmissionAction : byte
{
    Preserve,
    Hold,
    WatchdogPermit,
    Reset,
}

public enum TaxiStandAdmissionDecisionReason : byte
{
    NotDispatcherOpportunity,
    RequestNotPristine,
    BelowLimit,
    FeatureDisabled,
    InvalidLimit,
    InvalidObservation,
    CapacityReached,
    WatchdogThresholdReached,
}

public readonly record struct TaxiStandAdmissionObservation(
    bool FeatureEnabled,
    int MaximumManagedTaxis,
    int ManagedTaxiCount,
    bool IsDispatcherOpportunity,
    bool IsPristineReciprocalStandRequest,
    bool IsSameTrackedRequest,
    int ConsecutiveDeferrals);

public readonly record struct TaxiStandAdmissionDecision(
    TaxiStandAdmissionAction Action,
    int NextConsecutiveDeferrals,
    TaxiStandAdmissionDecisionReason Reason);

/// <summary>
/// Pure policy for logical taxi-stand admission. This is not physical berth
/// capacity: it meters only a pristine vanilla stand request before path
/// search and never authorizes a taxi, route, target, or stand-buffer write.
/// </summary>
public static class TaxiStandAdmissionPolicy
{
    public const int MinimumManagedTaxiLimit = 1;
    public const int MaximumManagedTaxiLimit = 20;

    /// <summary>
    /// Number of actual path-enqueue opportunities held between periodic
    /// retry permits for a continuously pristine saturated stand request.
    /// </summary>
    public const int MaximumConsecutiveDeferrals = 8;

    public const byte SingleOpportunityCooldown = 1;
    public const int DispatcherFrameShift = 4;
    public const uint DispatcherGroupMask = 0xFu;
    public const uint DispatcherLookAheadGroups = 4u;
    public const int DispatcherGroupCount = 16;
    public const int InitialWarmupDispatcherOpportunities = DispatcherGroupCount;

    public static bool IsSupportedLimit(int limit)
    {
        return limit >= MinimumManagedTaxiLimit
            && limit <= MaximumManagedTaxiLimit;
    }

    public static uint GetCurrentDispatcherGroup(uint simulationFrameIndex)
    {
        return (simulationFrameIndex >> DispatcherFrameShift) & DispatcherGroupMask;
    }

    public static uint GetNextDispatcherOpportunityGroup(uint simulationFrameIndex)
    {
        return (GetCurrentDispatcherGroup(simulationFrameIndex) + DispatcherLookAheadGroups)
            & DispatcherGroupMask;
    }

    public static bool IsMatchingDispatcherOpportunity(
        uint simulationFrameIndex,
        uint requestUpdateFrameIndex)
    {
        return requestUpdateFrameIndex <= DispatcherGroupMask
            && requestUpdateFrameIndex
                == GetNextDispatcherOpportunityGroup(simulationFrameIndex);
    }

    /// <summary>
    /// Consumes one aligned system update from a full dispatcher-group warm-up
    /// cycle. Invalid positive state is bounded before it is consumed.
    /// </summary>
    public static int ConsumeWarmupOpportunity(int remainingOpportunities)
    {
        if (remainingOpportunities <= 0)
        {
            return 0;
        }

        int bounded = remainingOpportunities > InitialWarmupDispatcherOpportunities
            ? InitialWarmupDispatcherOpportunities
            : remainingOpportunities;
        return bounded - 1;
    }

    /// <summary>
    /// Replacement, deletion, dispatch, or path ownership ends the tracked
    /// request's transient deferral lifecycle. Vanilla cooldowns and
    /// nonmatching update buckets deliberately do not.
    /// </summary>
    public static bool ShouldResetTrackedRequest(
        bool hasTrackedState,
        bool currentRequestMatches,
        bool trackedRequestIsLive,
        bool trackedRequestIsDispatched,
        bool trackedRequestHasPathInformation,
        bool trackedRequestHasPathElements)
    {
        return hasTrackedState
            && (!currentRequestMatches
                || !trackedRequestIsLive
                || trackedRequestIsDispatched
                || trackedRequestHasPathInformation
                || trackedRequestHasPathElements);
    }

    public static bool IsSupportedActiveStand(
        bool isActive,
        bool allowsEntry,
        bool isTaxiTransport,
        bool isPassengerTransport)
    {
        return isActive
            && allowsEntry
            && isTaxiTransport
            && isPassengerTransport;
    }

    public static TaxiStandAdmissionDecision Evaluate(
        in TaxiStandAdmissionObservation observation)
    {
        if (observation.ManagedTaxiCount < 0
            || observation.ConsecutiveDeferrals < 0
            || observation.ConsecutiveDeferrals > MaximumConsecutiveDeferrals)
        {
            return Reset(TaxiStandAdmissionDecisionReason.InvalidObservation);
        }

        if (!observation.FeatureEnabled)
        {
            return Reset(TaxiStandAdmissionDecisionReason.FeatureDisabled);
        }

        if (!IsSupportedLimit(observation.MaximumManagedTaxis))
        {
            return Reset(TaxiStandAdmissionDecisionReason.InvalidLimit);
        }

        if (observation.ManagedTaxiCount < observation.MaximumManagedTaxis)
        {
            return Reset(TaxiStandAdmissionDecisionReason.BelowLimit);
        }

        if (!observation.IsDispatcherOpportunity)
        {
            return Preserve(
                observation.ConsecutiveDeferrals,
                TaxiStandAdmissionDecisionReason.NotDispatcherOpportunity);
        }

        if (!observation.IsPristineReciprocalStandRequest)
        {
            return Preserve(
                observation.ConsecutiveDeferrals,
                TaxiStandAdmissionDecisionReason.RequestNotPristine);
        }

        int effectiveDeferrals = observation.IsSameTrackedRequest
            ? observation.ConsecutiveDeferrals
            : 0;
        if (effectiveDeferrals >= MaximumConsecutiveDeferrals)
        {
            return new TaxiStandAdmissionDecision(
                TaxiStandAdmissionAction.WatchdogPermit,
                NextConsecutiveDeferrals: 0,
                TaxiStandAdmissionDecisionReason.WatchdogThresholdReached);
        }

        return new TaxiStandAdmissionDecision(
            TaxiStandAdmissionAction.Hold,
            IncrementDeferrals(effectiveDeferrals),
            TaxiStandAdmissionDecisionReason.CapacityReached);
    }

    private static TaxiStandAdmissionDecision Preserve(
        int deferrals,
        TaxiStandAdmissionDecisionReason reason)
    {
        return new TaxiStandAdmissionDecision(
            TaxiStandAdmissionAction.Preserve,
            deferrals,
            reason);
    }

    private static TaxiStandAdmissionDecision Reset(
        TaxiStandAdmissionDecisionReason reason)
    {
        return new TaxiStandAdmissionDecision(
            TaxiStandAdmissionAction.Reset,
            NextConsecutiveDeferrals: 0,
            reason);
    }

    private static int IncrementDeferrals(int deferrals)
    {
        return deferrals >= MaximumConsecutiveDeferrals
            ? MaximumConsecutiveDeferrals
            : deferrals + 1;
    }
}
