using System;
using System.Collections.Generic;

namespace TaxiStandOrganizer.Policy;

public enum RouteProbeStatus : byte
{
    Unknown,
    Reachable,
    Unreachable,
    Stale,
}

public enum AssignmentApplyStatus : byte
{
    None,
    Pending,
    Applied,
    Rejected,
}

public enum CitizenStandPhase : byte
{
    Unmanaged,
    Probing,
    CommitPending,
    Walking,
    HandoffPending,
    CleanupPending,
    FailOpenCooldown,
}

public enum CitizenStandCommand : byte
{
    None,
    ProbeWalkingRoutes,
    CommitWalkingPath,
    ClearModPathAndProbe,
    HandOffAtStand,
    ReleaseControl,
    PreserveVanilla,
    ClearModPathAndPreserveVanilla,
}

public enum CitizenStandDecisionReason : byte
{
    None,
    Ineligible,
    VanillaOwnsTrip,
    FeatureDisabled,
    WorldChanged,
    TopologyChanged,
    ProbeStarted,
    AwaitingProbe,
    StandSelected,
    AwaitingCommit,
    CommitApplied,
    CommitRejected,
    CommitTimedOut,
    TargetInvalid,
    PathFailed,
    NoProgress,
    ProbeFailed,
    AlternateProbeStarted,
    RetryLimitReached,
    CooldownActive,
    CooldownElapsed,
    StandReached,
    AwaitingHandoff,
    HandoffRejected,
    HandoffTimedOut,
    AwaitingCleanup,
    CleanupRetry,
    CleanupApplied,
}

public readonly record struct StandRouteOption(
    ulong StandId,
    RouteProbeStatus RouteStatus,
    uint OperationToken,
    long TopologyVersion,
    long WalkingCost,
    int WaitingPassengers,
    bool Active,
    bool AllowsEnter);

public readonly record struct StandSelection(bool Found, StandRouteOption Option);

public readonly record struct CitizenStandState(
    CitizenStandPhase Phase,
    ulong TargetStandId,
    ulong LastFailedStandId,
    uint WorldEpoch,
    long TopologyVersion,
    uint OperationToken,
    byte Attempts,
    long DeadlineTick,
    long CooldownUntilTick,
    bool OwnsCommittedTrip);

public readonly record struct CitizenStandObservation(
    long NowTick,
    uint WorldEpoch,
    long TopologyVersion,
    bool FeatureEnabled,
    bool InProtectedCatchment,
    bool HasCurbTaxiIntent,
    bool HasAssignedRideRequest,
    bool IsInVehicle,
    bool TargetReached,
    bool TargetStillValid,
    bool PathFailed,
    bool ProgressObserved,
    bool RouteProbeComplete,
    uint RouteProbeOperationToken,
    uint LastApplyOperationToken,
    AssignmentApplyStatus LastApplyStatus);

public readonly record struct CitizenStandPolicyConfig(
    byte MaximumAttempts,
    long ProbeTimeoutTicks,
    long CommitTimeoutTicks,
    long WalkingProgressTimeoutTicks,
    long FailOpenCooldownTicks,
    int OverloadPassengerThreshold)
{
    public static CitizenStandPolicyConfig Default => new(
        MaximumAttempts: 3,
        ProbeTimeoutTicks: 256,
        CommitTimeoutTicks: 64,
        WalkingProgressTimeoutTicks: 2_048,
        FailOpenCooldownTicks: 4_096,
        OverloadPassengerThreshold: 12);
}

public readonly record struct CitizenStandDecision(
    CitizenStandState NextState,
    CitizenStandCommand Command,
    ulong TargetStandId,
    uint OperationToken,
    CitizenStandDecisionReason Reason);

/// <summary>
/// Pure assignment and recovery policy. Game-facing systems remain responsible
/// for pedestrian path probes and for applying a selected path atomically with
/// removal of the still-empty curb ride marker.
/// A pedestrian path to the stand alone does not prove that vanilla can board
/// the subsequent taxi leg; no game-facing adapter activates this policy yet.
/// </summary>
public static class StandAssignmentPolicy
{
    /// <summary>
    /// Returns whether a game-facing adapter may still execute an asynchronous
    /// command. The adapter must check this phase-and-token precondition in the
    /// same transaction that mutates citizen/path state.
    /// </summary>
    public static bool IsCommandCurrent(
        in CitizenStandState state,
        CitizenStandCommand command,
        uint operationToken)
    {
        if (operationToken == 0 || operationToken != state.OperationToken)
        {
            return false;
        }

        return command switch
        {
            CitizenStandCommand.ProbeWalkingRoutes =>
                state.Phase == CitizenStandPhase.Probing,
            CitizenStandCommand.ClearModPathAndProbe =>
                state.Phase == CitizenStandPhase.Probing,
            CitizenStandCommand.CommitWalkingPath =>
                state.Phase == CitizenStandPhase.CommitPending,
            CitizenStandCommand.HandOffAtStand =>
                state.Phase == CitizenStandPhase.HandoffPending,
            CitizenStandCommand.ClearModPathAndPreserveVanilla =>
                state.Phase == CitizenStandPhase.CleanupPending,
            _ => false,
        };
    }

    public static StandSelection SelectBestReachableStand(
        IReadOnlyList<StandRouteOption> options,
        uint expectedOperationToken,
        long currentTopologyVersion,
        ulong excludedStandId,
        int overloadPassengerThreshold)
    {
        int overloadThreshold = Math.Max(0, overloadPassengerThreshold);
        bool found = false;
        StandRouteOption best = default;

        for (int i = 0; i < options.Count; i++)
        {
            StandRouteOption candidate = options[i];
            if (candidate.StandId == 0
                || candidate.StandId == excludedStandId
                || !candidate.Active
                || !candidate.AllowsEnter
                || candidate.RouteStatus != RouteProbeStatus.Reachable
                || candidate.OperationToken != expectedOperationToken
                || candidate.TopologyVersion != currentTopologyVersion
                || candidate.WalkingCost < 0)
            {
                continue;
            }

            if (!found || IsBetter(candidate, best, overloadThreshold))
            {
                found = true;
                best = candidate;
            }
        }

        return new StandSelection(found, best);
    }

    public static CitizenStandDecision Advance(
        in CitizenStandState state,
        in CitizenStandObservation observation,
        IReadOnlyList<StandRouteOption> routeOptions,
        in CitizenStandPolicyConfig config)
    {
        CitizenStandPolicyConfig safeConfig = Normalize(config);
        long now = Math.Max(0, observation.NowTick);
        bool commitJustApplied = state.Phase == CitizenStandPhase.CommitPending
            && observation.LastApplyOperationToken == state.OperationToken
            && observation.LastApplyStatus == AssignmentApplyStatus.Applied;
        bool handoffJustApplied = state.Phase == CitizenStandPhase.HandoffPending
            && observation.LastApplyOperationToken == state.OperationToken
            && observation.LastApplyStatus == AssignmentApplyStatus.Applied;

        if (observation.HasAssignedRideRequest || observation.IsInVehicle)
        {
            return Release(
                state,
                observation,
                CitizenStandCommand.PreserveVanilla,
                CitizenStandDecisionReason.VanillaOwnsTrip);
        }

        if (handoffJustApplied
            && state.WorldEpoch == observation.WorldEpoch
            && state.TopologyVersion == observation.TopologyVersion
            && observation.TargetStillValid)
        {
            return AdvanceHandoff(state, observation, safeConfig, now);
        }

        if (state.Phase == CitizenStandPhase.CleanupPending)
        {
            if (state.WorldEpoch != observation.WorldEpoch)
            {
                return StartCleanup(
                    state,
                    observation,
                    safeConfig,
                    CitizenStandDecisionReason.WorldChanged);
            }

            return AdvanceCleanup(state, observation, safeConfig, now);
        }

        if (!observation.FeatureEnabled)
        {
            return MayOwnOrApplyModPath(state, commitJustApplied)
                ? StartCleanup(
                    state,
                    observation,
                    safeConfig,
                    CitizenStandDecisionReason.FeatureDisabled)
                : Release(
                    state,
                    observation,
                    CitizenStandCommand.ReleaseControl,
                    CitizenStandDecisionReason.FeatureDisabled);
        }

        bool initialEligibility = observation.InProtectedCatchment
            && observation.HasCurbTaxiIntent;

        if (state.Phase == CitizenStandPhase.Unmanaged)
        {
            return initialEligibility
                ? StartProbe(
                    state,
                    observation,
                    safeConfig,
                    attempts: 0,
                    excludedStandId: 0,
                    CitizenStandDecisionReason.ProbeStarted)
                : Release(
                    state,
                    observation,
                    CitizenStandCommand.None,
                    CitizenStandDecisionReason.Ineligible);
        }

        if (state.WorldEpoch != observation.WorldEpoch)
        {
            if (MayOwnOrApplyModPath(state, commitJustApplied))
            {
                return StartCleanup(
                    state,
                    observation,
                    safeConfig,
                    CitizenStandDecisionReason.WorldChanged);
            }

            return initialEligibility
                ? StartProbe(
                    state,
                    observation,
                    safeConfig,
                    attempts: 0,
                    excludedStandId: 0,
                    CitizenStandDecisionReason.WorldChanged)
                : Release(
                    state,
                    observation,
                    CitizenStandCommand.ReleaseControl,
                    CitizenStandDecisionReason.WorldChanged);
        }

        if (state.Phase == CitizenStandPhase.FailOpenCooldown)
        {
            if (now < state.CooldownUntilTick)
            {
                return Decision(
                    state,
                    CitizenStandCommand.PreserveVanilla,
                    CitizenStandDecisionReason.CooldownActive);
            }

            return initialEligibility
                ? StartProbe(
                    state,
                    observation,
                    safeConfig,
                    attempts: 0,
                    excludedStandId: 0,
                    CitizenStandDecisionReason.CooldownElapsed)
                : Release(
                    state,
                    observation,
                    CitizenStandCommand.ReleaseControl,
                    CitizenStandDecisionReason.Ineligible);
        }

        if (state.Phase == CitizenStandPhase.CommitPending
            && !observation.HasCurbTaxiIntent
            && !state.OwnsCommittedTrip
            && !commitJustApplied)
        {
            return StartCleanup(
                state,
                observation,
                safeConfig,
                CitizenStandDecisionReason.Ineligible);
        }

        if (state.Phase == CitizenStandPhase.Probing
            && !observation.HasCurbTaxiIntent
            && !state.OwnsCommittedTrip
            && !commitJustApplied)
        {
            return Release(
                state,
                observation,
                CitizenStandCommand.ReleaseControl,
                CitizenStandDecisionReason.Ineligible);
        }

        if (state.TopologyVersion != observation.TopologyVersion)
        {
            if ((state.Phase == CitizenStandPhase.CommitPending
                    && !commitJustApplied)
                || state.Phase == CitizenStandPhase.HandoffPending)
            {
                return StartCleanup(
                    state,
                    observation,
                    safeConfig,
                    CitizenStandDecisionReason.TopologyChanged);
            }

            return Recover(
                state,
                observation,
                safeConfig,
                CitizenStandDecisionReason.TopologyChanged,
                clearAppliedPath: state.Phase == CitizenStandPhase.Walking
                    || state.OwnsCommittedTrip
                    || commitJustApplied);
        }

        if (state.Phase == CitizenStandPhase.HandoffPending)
        {
            if (!observation.TargetStillValid)
            {
                return StartCleanup(
                    state,
                    observation,
                    safeConfig,
                    CitizenStandDecisionReason.TargetInvalid);
            }

            return AdvanceHandoff(state, observation, safeConfig, now);
        }

        return state.Phase switch
        {
            CitizenStandPhase.Probing => AdvanceProbe(
                state,
                observation,
                routeOptions,
                safeConfig,
                now),
            CitizenStandPhase.CommitPending => AdvanceCommit(
                state,
                observation,
                safeConfig,
                now),
            CitizenStandPhase.Walking => AdvanceWalking(
                state,
                observation,
                safeConfig,
                now),
            _ => Release(
                state,
                observation,
                CitizenStandCommand.ReleaseControl,
                CitizenStandDecisionReason.Ineligible),
        };
    }

    private static CitizenStandDecision AdvanceProbe(
        in CitizenStandState state,
        in CitizenStandObservation observation,
        IReadOnlyList<StandRouteOption> routeOptions,
        in CitizenStandPolicyConfig config,
        long now)
    {
        bool currentProbeComplete = observation.RouteProbeComplete
            && observation.RouteProbeOperationToken == state.OperationToken;
        if (!currentProbeComplete)
        {
            return now >= state.DeadlineTick
                ? Recover(
                    state,
                    observation,
                    config,
                    CitizenStandDecisionReason.ProbeFailed,
                    clearAppliedPath: false)
                : Decision(
                    state,
                    CitizenStandCommand.None,
                    CitizenStandDecisionReason.AwaitingProbe);
        }

        StandSelection selection = SelectBestReachableStand(
            routeOptions,
            state.OperationToken,
            observation.TopologyVersion,
            state.LastFailedStandId,
            config.OverloadPassengerThreshold);

        if (selection.Found)
        {
            uint token = NextToken(state.OperationToken);
            CitizenStandState next = state with
            {
                Phase = CitizenStandPhase.CommitPending,
                TargetStandId = selection.Option.StandId,
                TopologyVersion = observation.TopologyVersion,
                OperationToken = token,
                DeadlineTick = AddTicks(now, config.CommitTimeoutTicks),
            };

            return new CitizenStandDecision(
                next,
                CitizenStandCommand.CommitWalkingPath,
                next.TargetStandId,
                token,
                CitizenStandDecisionReason.StandSelected);
        }

        return Recover(
            state,
            observation,
            config,
            CitizenStandDecisionReason.ProbeFailed,
            clearAppliedPath: false);
    }

    private static CitizenStandDecision AdvanceCommit(
        in CitizenStandState state,
        in CitizenStandObservation observation,
        in CitizenStandPolicyConfig config,
        long now)
    {
        bool currentApplyResult = observation.LastApplyOperationToken == state.OperationToken;
        bool commitApplied = currentApplyResult
            && observation.LastApplyStatus == AssignmentApplyStatus.Applied;

        bool commitRejected = currentApplyResult
            && observation.LastApplyStatus == AssignmentApplyStatus.Rejected;

        if (!observation.TargetStillValid)
        {
            if (commitRejected)
            {
                return Recover(
                    state,
                    observation,
                    config,
                    CitizenStandDecisionReason.TargetInvalid,
                    clearAppliedPath: false);
            }

            // A missing acknowledgement means the queued commit may still
            // execute. Invalidate its token and wait for cleanup instead of
            // abandoning ownership or issuing another commit concurrently.
            return StartCleanup(
                state,
                observation,
                config,
                CitizenStandDecisionReason.TargetInvalid);
        }

        if (commitApplied)
        {
            CitizenStandState next = state with
            {
                Phase = CitizenStandPhase.Walking,
                DeadlineTick = AddTicks(now, config.WalkingProgressTimeoutTicks),
                OwnsCommittedTrip = true,
            };
            return Decision(
                next,
                CitizenStandCommand.None,
                CitizenStandDecisionReason.CommitApplied);
        }

        if (commitRejected)
        {
            return Recover(
                state,
                observation,
                config,
                CitizenStandDecisionReason.CommitRejected,
                clearAppliedPath: false);
        }

        if (now >= state.DeadlineTick)
        {
            return StartCleanup(
                state,
                observation,
                config,
                CitizenStandDecisionReason.CommitTimedOut);
        }

        return Decision(
            state,
            CitizenStandCommand.None,
            CitizenStandDecisionReason.AwaitingCommit);
    }

    private static CitizenStandDecision AdvanceWalking(
        in CitizenStandState state,
        in CitizenStandObservation observation,
        in CitizenStandPolicyConfig config,
        long now)
    {
        // Arrival can be observed on the same update as stand invalidation
        // or path failure. Recovery must win before authorizing a handoff.
        if (!observation.TargetStillValid)
        {
            return Recover(
                state,
                observation,
                config,
                CitizenStandDecisionReason.TargetInvalid,
                clearAppliedPath: true);
        }

        if (observation.PathFailed)
        {
            return Recover(
                state,
                observation,
                config,
                CitizenStandDecisionReason.PathFailed,
                clearAppliedPath: true);
        }

        if (observation.TargetReached)
        {
            uint token = NextToken(state.OperationToken);
            CitizenStandState handoff = state with
            {
                Phase = CitizenStandPhase.HandoffPending,
                OperationToken = token,
                DeadlineTick = AddTicks(now, config.CommitTimeoutTicks),
            };
            return new CitizenStandDecision(
                handoff,
                CitizenStandCommand.HandOffAtStand,
                state.TargetStandId,
                token,
                CitizenStandDecisionReason.StandReached);
        }

        if (observation.ProgressObserved)
        {
            CitizenStandState renewed = state with
            {
                DeadlineTick = AddTicks(now, config.WalkingProgressTimeoutTicks),
            };
            return Decision(
                renewed,
                CitizenStandCommand.None,
                CitizenStandDecisionReason.None);
        }

        if (now >= state.DeadlineTick)
        {
            return Recover(
                state,
                observation,
                config,
                CitizenStandDecisionReason.NoProgress,
                clearAppliedPath: true);
        }

        return Decision(state, CitizenStandCommand.None, CitizenStandDecisionReason.None);
    }

    private static CitizenStandDecision AdvanceHandoff(
        in CitizenStandState state,
        in CitizenStandObservation observation,
        in CitizenStandPolicyConfig config,
        long now)
    {
        bool currentResult = observation.LastApplyOperationToken == state.OperationToken;
        if (currentResult
            && observation.LastApplyStatus == AssignmentApplyStatus.Applied)
        {
            CitizenStandState released = Unmanaged(observation, state.OperationToken);
            return Decision(
                released,
                CitizenStandCommand.None,
                CitizenStandDecisionReason.StandReached);
        }

        if (currentResult
            && observation.LastApplyStatus == AssignmentApplyStatus.Rejected)
        {
            return Recover(
                state,
                observation,
                config,
                CitizenStandDecisionReason.HandoffRejected,
                clearAppliedPath: true);
        }

        if (now >= state.DeadlineTick)
        {
            return StartCleanup(
                state,
                observation,
                config,
                CitizenStandDecisionReason.HandoffTimedOut);
        }

        return Decision(
            state,
            CitizenStandCommand.None,
            CitizenStandDecisionReason.AwaitingHandoff);
    }

    private static CitizenStandDecision AdvanceCleanup(
        in CitizenStandState state,
        in CitizenStandObservation observation,
        in CitizenStandPolicyConfig config,
        long now)
    {
        bool currentResult = observation.LastApplyOperationToken == state.OperationToken;
        if (currentResult
            && observation.LastApplyStatus == AssignmentApplyStatus.Applied)
        {
            CitizenStandState cooldown = state with
            {
                Phase = CitizenStandPhase.FailOpenCooldown,
                TargetStandId = 0,
                DeadlineTick = 0,
                CooldownUntilTick = AddTicks(now, config.FailOpenCooldownTicks),
                OwnsCommittedTrip = false,
            };
            return Decision(
                cooldown,
                CitizenStandCommand.None,
                CitizenStandDecisionReason.CleanupApplied);
        }

        if ((currentResult
                && observation.LastApplyStatus == AssignmentApplyStatus.Rejected)
            || now >= state.DeadlineTick)
        {
            uint token = NextToken(state.OperationToken);
            CitizenStandState retry = state with
            {
                OperationToken = token,
                DeadlineTick = AddTicks(now, config.CommitTimeoutTicks),
            };
            return new CitizenStandDecision(
                retry,
                CitizenStandCommand.ClearModPathAndPreserveVanilla,
                TargetStandId: 0,
                token,
                CitizenStandDecisionReason.CleanupRetry);
        }

        return Decision(
            state,
            CitizenStandCommand.None,
            CitizenStandDecisionReason.AwaitingCleanup);
    }

    private static CitizenStandDecision Recover(
        in CitizenStandState state,
        in CitizenStandObservation observation,
        in CitizenStandPolicyConfig config,
        CitizenStandDecisionReason reason,
        bool clearAppliedPath)
    {
        byte attempts = state.Attempts == byte.MaxValue
            ? byte.MaxValue
            : (byte)(state.Attempts + 1);
        bool ownsCommittedFlow = state.OwnsCommittedTrip || clearAppliedPath;

        if (attempts >= config.MaximumAttempts)
        {
            if (ownsCommittedFlow)
            {
                CitizenStandState cleanupSource = state with { Attempts = attempts };
                return StartCleanup(
                    cleanupSource,
                    observation,
                    config,
                    CitizenStandDecisionReason.RetryLimitReached);
            }

            CitizenStandState cooldown = new(
                CitizenStandPhase.FailOpenCooldown,
                TargetStandId: 0,
                LastFailedStandId: state.TargetStandId,
                observation.WorldEpoch,
                observation.TopologyVersion,
                NextToken(state.OperationToken),
                attempts,
                DeadlineTick: 0,
                CooldownUntilTick: AddTicks(
                    Math.Max(0, observation.NowTick),
                    config.FailOpenCooldownTicks),
                OwnsCommittedTrip: false);
            return Decision(
                cooldown,
                CitizenStandCommand.PreserveVanilla,
                CitizenStandDecisionReason.RetryLimitReached);
        }

        CitizenStandState probing = new(
            CitizenStandPhase.Probing,
            TargetStandId: 0,
            LastFailedStandId: state.TargetStandId,
            observation.WorldEpoch,
            observation.TopologyVersion,
            NextToken(state.OperationToken),
            attempts,
            DeadlineTick: AddTicks(
                Math.Max(0, observation.NowTick),
                config.ProbeTimeoutTicks),
            CooldownUntilTick: 0,
            ownsCommittedFlow);

        CitizenStandCommand command = clearAppliedPath
            ? CitizenStandCommand.ClearModPathAndProbe
            : CitizenStandCommand.ProbeWalkingRoutes;
        CitizenStandDecisionReason recoveryReason = reason == CitizenStandDecisionReason.ProbeFailed
            ? CitizenStandDecisionReason.ProbeFailed
            : CitizenStandDecisionReason.AlternateProbeStarted;

        return Decision(probing, command, recoveryReason);
    }

    private static CitizenStandDecision StartCleanup(
        in CitizenStandState previous,
        in CitizenStandObservation observation,
        in CitizenStandPolicyConfig config,
        CitizenStandDecisionReason reason)
    {
        long now = Math.Max(0, observation.NowTick);
        uint token = NextToken(previous.OperationToken);
        CitizenStandState cleanup = new(
            CitizenStandPhase.CleanupPending,
            TargetStandId: 0,
            LastFailedStandId: previous.TargetStandId,
            observation.WorldEpoch,
            observation.TopologyVersion,
            token,
            previous.Attempts,
            DeadlineTick: AddTicks(now, config.CommitTimeoutTicks),
            CooldownUntilTick: AddTicks(now, config.FailOpenCooldownTicks),
            OwnsCommittedTrip: true);
        return new CitizenStandDecision(
            cleanup,
            CitizenStandCommand.ClearModPathAndPreserveVanilla,
            TargetStandId: 0,
            token,
            reason);
    }

    private static CitizenStandDecision StartProbe(
        in CitizenStandState previous,
        in CitizenStandObservation observation,
        in CitizenStandPolicyConfig config,
        byte attempts,
        ulong excludedStandId,
        CitizenStandDecisionReason reason)
    {
        CitizenStandState next = new(
            CitizenStandPhase.Probing,
            TargetStandId: 0,
            LastFailedStandId: excludedStandId,
            observation.WorldEpoch,
            observation.TopologyVersion,
            NextToken(previous.OperationToken),
            attempts,
            DeadlineTick: AddTicks(
                Math.Max(0, observation.NowTick),
                config.ProbeTimeoutTicks),
            CooldownUntilTick: 0,
            OwnsCommittedTrip: false);

        return Decision(next, CitizenStandCommand.ProbeWalkingRoutes, reason);
    }

    private static CitizenStandDecision Release(
        in CitizenStandState previous,
        in CitizenStandObservation observation,
        CitizenStandCommand command,
        CitizenStandDecisionReason reason)
    {
        uint operationToken = previous.Phase == CitizenStandPhase.Unmanaged
            ? previous.OperationToken
            : NextToken(previous.OperationToken);
        CitizenStandState state = Unmanaged(observation, operationToken);
        return Decision(state, command, reason);
    }

    private static bool MayOwnOrApplyModPath(
        in CitizenStandState state,
        bool commitJustApplied)
    {
        return state.OwnsCommittedTrip
            || commitJustApplied
            || state.Phase is CitizenStandPhase.CommitPending
                or CitizenStandPhase.Walking
                or CitizenStandPhase.HandoffPending;
    }

    private static CitizenStandState Unmanaged(
        in CitizenStandObservation observation,
        uint operationToken)
    {
        return new CitizenStandState(
            CitizenStandPhase.Unmanaged,
            TargetStandId: 0,
            LastFailedStandId: 0,
            observation.WorldEpoch,
            observation.TopologyVersion,
            operationToken,
            Attempts: 0,
            DeadlineTick: 0,
            CooldownUntilTick: 0,
            OwnsCommittedTrip: false);
    }

    private static CitizenStandDecision Decision(
        in CitizenStandState state,
        CitizenStandCommand command,
        CitizenStandDecisionReason reason)
    {
        return new CitizenStandDecision(
            state,
            command,
            state.TargetStandId,
            state.OperationToken,
            reason);
    }

    private static bool IsBetter(
        in StandRouteOption candidate,
        in StandRouteOption current,
        int overloadThreshold)
    {
        int candidateWaiting = Math.Max(0, candidate.WaitingPassengers);
        int currentWaiting = Math.Max(0, current.WaitingPassengers);
        bool candidateOverloaded = candidateWaiting > overloadThreshold;
        bool currentOverloaded = currentWaiting > overloadThreshold;

        if (candidateOverloaded != currentOverloaded)
        {
            return !candidateOverloaded;
        }

        if (candidate.WalkingCost != current.WalkingCost)
        {
            return candidate.WalkingCost < current.WalkingCost;
        }

        if (candidateWaiting != currentWaiting)
        {
            return candidateWaiting < currentWaiting;
        }

        return candidate.StandId < current.StandId;
    }

    private static CitizenStandPolicyConfig Normalize(in CitizenStandPolicyConfig config)
    {
        return new CitizenStandPolicyConfig(
            MaximumAttempts: Math.Max((byte)1, config.MaximumAttempts),
            ProbeTimeoutTicks: Math.Max(1, config.ProbeTimeoutTicks),
            CommitTimeoutTicks: Math.Max(1, config.CommitTimeoutTicks),
            WalkingProgressTimeoutTicks: Math.Max(1, config.WalkingProgressTimeoutTicks),
            FailOpenCooldownTicks: Math.Max(1, config.FailOpenCooldownTicks),
            OverloadPassengerThreshold: Math.Max(0, config.OverloadPassengerThreshold));
    }

    private static long AddTicks(long value, long delta)
    {
        long safeValue = Math.Max(0, value);
        long safeDelta = Math.Max(1, delta);
        return safeValue > long.MaxValue - safeDelta
            ? long.MaxValue
            : safeValue + safeDelta;
    }

    private static uint NextToken(uint token)
    {
        return token == uint.MaxValue ? 1u : token + 1u;
    }
}
