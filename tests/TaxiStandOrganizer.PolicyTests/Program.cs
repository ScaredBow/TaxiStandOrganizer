using TaxiStandOrganizer.Components;
using TaxiStandOrganizer.Policy;

var tests = new (string Name, Action Run)[]
{
    ("radius includes its boundary", () =>
        Equal(true, TaxiStandPolicy.IsWithinRadiusSquared(40_000f, 200f))),
    ("radius excludes a point just outside its boundary", () =>
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(40_000.01f, 200f))),
    ("radius rejects a negative squared distance", () =>
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(-1f, 200f))),
    ("radius rejects non-numeric inputs", () =>
    {
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(float.NaN, 200f));
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(100f, float.NaN));
    }),
    ("invalid radius disables the catchment", () =>
    {
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(0f, 0f));
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(0f, -25f));
    }),
    ("out-of-range radius settings fail closed", () =>
    {
        Equal(false, TaxiStandPolicy.IsSupportedPickupRadius(int.MinValue));
        Equal(false, TaxiStandPolicy.IsSupportedPickupRadius(24));
        Equal(true, TaxiStandPolicy.IsSupportedPickupRadius(25));
        Equal(true, TaxiStandPolicy.IsSupportedPickupRadius(500));
        Equal(false, TaxiStandPolicy.IsSupportedPickupRadius(501));
        Equal(false, TaxiStandPolicy.IsSupportedPickupRadius(int.MaxValue));
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(0f, int.MaxValue));
    }),
    ("all supported radius boundaries are stable", VerifySupportedRadiusBoundaries),
    ("corrupt numeric settings are clamped to UI bounds", VerifyNumericSettingsBounds),
    ("numeric settings preserve valid values and ordered queue thresholds", VerifyNumericSettingsOrdering),
    ("grid cell packing keeps signed coordinate fields disjoint", VerifyGridCellPacking),
    ("stand signatures ignore collection order but detect topology changes", VerifyStandSignature),
    ("unassigned curb call is eligible", () =>
        Equal(true, TaxiStandPolicy.ShouldCancelPendingCurbRide(true, false, false, true, true))),
    ("assigned request is never cancelled", () =>
        Equal(false, TaxiStandPolicy.ShouldCancelPendingCurbRide(true, true, false, true, true))),
    ("active vanilla transport state is never cancelled", () =>
        Equal(false, TaxiStandPolicy.ShouldCancelPendingCurbRide(true, false, true, true, true))),
    ("disabled feature never cancels", () =>
        Equal(false, TaxiStandPolicy.ShouldCancelPendingCurbRide(false, false, false, true, true))),
    ("unsuppressed lane is never cancelled", () =>
        Equal(false, TaxiStandPolicy.ShouldCancelPendingCurbRide(true, false, false, false, true))),
    ("a pending or stuck path keeps its curb call", () =>
        Equal(false, TaxiStandPolicy.ShouldCancelPendingCurbRide(true, false, false, true, false))),
    ("curb cancellation truth table has exactly one eligible state", VerifyCancellationTruthTable),
    ("catchment reconciliation reacts to every authoritative change signal", VerifyCatchmentReconcileSignals),
    ("periodic catchment audit is a safety net rather than a road-edit dependency", VerifyCatchmentReconcileSafetyAudit),
    ("stand selection ignores unreachable, stale, and late routes", VerifyStandSelectionSafety),
    ("stand selection is deterministic and avoids overload when possible", VerifyStandSelectionOrder),
    ("citizen assignment completes probe, atomic commit, walk, and handoff", VerifyCitizenAssignmentLifecycle),
    ("arrival cannot override target invalidation or path failure", VerifyCitizenArrivalInvalidation),
    ("assigned and in-vehicle citizens remain vanilla-owned", VerifyCitizenOwnershipGuard),
    ("rejected citizen commit probes an alternate stand", VerifyCitizenAlternateRecovery),
    ("late probe and apply results cannot advance current work", VerifyCitizenTokenCorrelation),
    ("stale citizen commands fail phase-and-token preconditions", VerifyCitizenCommandPreconditions),
    ("operation tokens remain monotonic across citizen trips", VerifyCitizenCrossTripTokens),
    ("same-frame applied paths remain owned during invalidation", VerifyCitizenAppliedInvalidation),
    ("citizen retries are bounded by a fail-open cooldown", VerifyCitizenRetryLimit),
    ("committed citizen recovery survives curb-marker removal", VerifyCitizenPathFailureRecovery),
    ("final committed failure clears the mod path before fail-open", VerifyCitizenFinalFailureCleanup),
    ("owned retry exhaustion restores vanilla from every phase", VerifyCitizenOwnedRetryCleanup),
    ("cleanup remains owned until a correlated acknowledgement", VerifyCitizenCleanupAcknowledgement),
    ("feature disable cleans up an owned walking path", VerifyCitizenDisableCleanup),
    ("citizen world changes and maximum ticks fail safely", VerifyCitizenWorldAndTickSafety),
    ("persistent schema accepts only exact v1", VerifyPersistentSchemaVersion),
    ("lane cleanup requires valid v1 and the owned zero write", VerifyLaneBaselineOwnership),
    ("fee cleanup requires valid active v1 and the exact last write", VerifyFeeBaselineOwnership),
    ("serialized component wire order and v1 factories round trip", VerifyPersistentWireOrder),
    ("unsupported versions with frozen v1 shapes round trip and stay aligned", VerifyUnsupportedVersionRoundTrip),
    ("truncated component reads never partially authorize state", VerifyTruncatedComponentReads),
    ("fee cleanup restores only this mod's last write", () =>
    {
        Equal(true, TaxiStandPolicy.ShouldRestoreCrowdingFee(250, 100, 250));
        Equal(false, TaxiStandPolicy.ShouldRestoreCrowdingFee(100, 100, 250));
        Equal(false, TaxiStandPolicy.ShouldRestoreCrowdingFee(175, 100, 250));
    }),
    ("fee is unchanged below soft limit", () =>
        Equal((ushort)100, TaxiStandPolicy.ComputeCrowdingFee(100, 12, 12, 30, 150))),
    ("fee interpolates between limits", () =>
        Equal((ushort)175, TaxiStandPolicy.ComputeCrowdingFee(100, 21, 12, 30, 150))),
    ("fee reaches maximum at hard limit", () =>
        Equal((ushort)250, TaxiStandPolicy.ComputeCrowdingFee(100, 30, 12, 30, 150))),
    ("fee stays capped above hard limit", () =>
        Equal((ushort)250, TaxiStandPolicy.ComputeCrowdingFee(100, 500, 12, 30, 150))),
    ("fee never overflows ushort", () =>
        Equal(ushort.MaxValue, TaxiStandPolicy.ComputeCrowdingFee(ushort.MaxValue, 500, 1, 2, 400))),
    ("zero base fee remains zero", () =>
        Equal((ushort)0, TaxiStandPolicy.ComputeCrowdingFee(0, 500, 12, 30, 150))),
    ("negative inputs cannot create crowding pressure", () =>
    {
        Equal((ushort)100, TaxiStandPolicy.ComputeCrowdingFee(100, -1, 12, 30, 150));
        Equal((ushort)100, TaxiStandPolicy.ComputeCrowdingFee(100, 50, 12, 30, -1));
    }),
    ("bad hard limit is normalized", () =>
        Equal((ushort)200, TaxiStandPolicy.ComputeCrowdingFee(100, 11, 10, 5, 100))),
    ("maximum integer soft limit cannot overflow normalization", () =>
        Equal(
            (ushort)100,
            TaxiStandPolicy.ComputeCrowdingFee(100, int.MaxValue, int.MaxValue, int.MaxValue, 150))),
    ("maximum integer markup saturates safely", () =>
        Equal(
            ushort.MaxValue,
            TaxiStandPolicy.ComputeCrowdingFee(100, 30, 12, 30, int.MaxValue))),
    ("half-unit crowding fee rounds away from zero", () =>
        Equal((ushort)2, TaxiStandPolicy.ComputeCrowdingFee(1, 1, 0, 2, 100))),
    ("crowding fee is monotonic and bounded across supported settings", VerifyFeeInvariants),
    ("managed taxi admission limit accepts only supported settings", VerifyAdmissionLimitBoundaries),
    ("dispatcher opportunity formula matches all sixteen request groups", VerifyAdmissionDispatcherOpportunities),
    ("post-load admission warm-up consumes exactly one full dispatcher cycle", VerifyAdmissionWarmupCycle),
    ("only active supported taxi passenger stands are admitted", VerifyAdmissionStandSupportTruthTable),
    ("admission guard combinations fail open exhaustively", VerifyAdmissionGuardTruthTable),
    ("eight actual dispatcher opportunities are held before one watchdog permit", VerifyAdmissionWatchdogSequence),
    ("watchdog permits repeat only after each fresh eight-hold budget", VerifyAdmissionWatchdogPeriodicity),
    ("a changed stand request starts a fresh bounded deferral count", VerifyAdmissionRequestChange),
    ("tracked request lifecycle reset rules are exhaustive", VerifyAdmissionRequestLifecycleReset),
    ("below-limit, disabled, and invalid observations reset transient admission", VerifyAdmissionResetDecisions),
};

int failures = 0;
foreach ((string name, Action run) in tests)
{
    try
    {
        run();
        Console.WriteLine($"PASS  {name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL  {name}: {exception.Message}");
    }
}

Console.WriteLine($"{tests.Length - failures}/{tests.Length} policy tests passed.");
return failures == 0 ? 0 : 1;

static void Equal<T>(T expected, T actual)
    where T : notnull
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"Expected {expected}; got {actual}.");
    }
}

static void VerifySupportedRadiusBoundaries()
{
    for (int radius = 25; radius <= 500; radius += 25)
    {
        float boundarySquared = radius * radius;
        Equal(true, TaxiStandPolicy.IsWithinRadiusSquared(boundarySquared, radius));
        Equal(false, TaxiStandPolicy.IsWithinRadiusSquared(boundarySquared + 1f, radius));
    }
}

static void VerifyNumericSettingsBounds()
{
    TaxiStandNumericSettings low = TaxiStandPolicy.NormalizeNumericSettings(
        int.MinValue,
        int.MinValue,
        int.MinValue,
        int.MinValue,
        int.MinValue);
    Equal(TaxiStandPolicy.MinimumPickupRadiusMeters, low.PickupRadiusMeters);
    Equal(TaxiStandAdmissionPolicy.MinimumManagedTaxiLimit, low.MaximumManagedTaxisPerStand);
    Equal(TaxiStandPolicy.MinimumSoftQueueLimit, low.SoftQueueLimit);
    Equal(TaxiStandPolicy.MinimumHardQueueLimit, low.HardQueueLimit);
    Equal(TaxiStandPolicy.MinimumCrowdingMarkupPercent, low.MaximumCrowdingMarkupPercent);

    TaxiStandNumericSettings high = TaxiStandPolicy.NormalizeNumericSettings(
        int.MaxValue,
        int.MaxValue,
        int.MaxValue,
        int.MaxValue,
        int.MaxValue);
    Equal(TaxiStandPolicy.MaximumPickupRadiusMeters, high.PickupRadiusMeters);
    Equal(TaxiStandAdmissionPolicy.MaximumManagedTaxiLimit, high.MaximumManagedTaxisPerStand);
    Equal(TaxiStandPolicy.MaximumSoftQueueLimit, high.SoftQueueLimit);
    Equal(TaxiStandPolicy.MaximumHardQueueLimit, high.HardQueueLimit);
    Equal(TaxiStandPolicy.MaximumCrowdingMarkupPercent, high.MaximumCrowdingMarkupPercent);
}

static void VerifyNumericSettingsOrdering()
{
    TaxiStandNumericSettings valid = TaxiStandPolicy.NormalizeNumericSettings(
        200,
        4,
        12,
        30,
        150);
    Equal(new TaxiStandNumericSettings(200, 4, 12, 30, 150), valid);

    TaxiStandNumericSettings reversed = TaxiStandPolicy.NormalizeNumericSettings(
        200,
        4,
        100,
        2,
        150);
    Equal(100, reversed.SoftQueueLimit);
    Equal(101, reversed.HardQueueLimit);
}

static void VerifyGridCellPacking()
{
    var keys = new HashSet<long>();
    for (int x = -16; x <= 16; x++)
    {
        for (int z = -16; z <= 16; z++)
        {
            Equal(true, keys.Add(TaxiStandPolicy.PackGridCell(x, z)));
        }
    }

    Equal(33 * 33, keys.Count);
    Equal(0L, TaxiStandPolicy.PackGridCell(0, 0));
    Equal(-1L, TaxiStandPolicy.PackGridCell(-1, -1));

    int[] extremes = { int.MinValue, -1, 0, int.MaxValue };
    keys.Clear();
    foreach (int x in extremes)
    {
        foreach (int z in extremes)
        {
            Equal(true, keys.Add(TaxiStandPolicy.PackGridCell(x, z)));
        }
    }

    Equal(extremes.Length * extremes.Length, keys.Count);
}

static void VerifyStandSignature()
{
    var positions = new (uint X, uint Y, uint Z)[]
    {
        (0x3F800000u, 0x40000000u, 0x40400000u),
        (0xC0800000u, 0u, 0x40A00000u),
        (0x41200000u, 0xC1200000u, 0x3E800000u),
    };

    ulong forward = StandSignature(positions);
    ulong reordered = StandSignature(new[] { positions[2], positions[0], positions[1] });
    ulong moved = StandSignature(new[]
    {
        positions[0],
        positions[1],
        (positions[2].X, positions[2].Y, positions[2].Z + 1u),
    });
    ulong duplicated = StandSignature(new[]
    {
        positions[0],
        positions[1],
        positions[2],
        positions[2],
    });

    Equal(forward, reordered);
    Equal(false, forward == moved);
    Equal(false, forward == duplicated);
    Throws<ArgumentOutOfRangeException>(() =>
        TaxiStandPolicy.FinalizeStandPositionSignature(0, -1));
}

static ulong StandSignature(IEnumerable<(uint X, uint Y, uint Z)> positions)
{
    ulong aggregate = 0;
    int count = 0;
    foreach ((uint x, uint y, uint z) in positions)
    {
        aggregate = TaxiStandPolicy.AccumulateStandPositionSignature(aggregate, x, y, z);
        count++;
    }

    return TaxiStandPolicy.FinalizeStandPositionSignature(aggregate, count);
}

static void VerifyCancellationTruthTable()
{
    int eligibleStates = 0;
    foreach (bool featureEnabled in new[] { false, true })
    {
        foreach (bool hasAssignedRequest in new[] { false, true })
        {
            foreach (bool hasActiveTransportState in new[] { false, true })
            {
                foreach (bool laneIsSuppressed in new[] { false, true })
                {
                    foreach (bool pathCanReplan in new[] { false, true })
                    {
                        bool actual = TaxiStandPolicy.ShouldCancelPendingCurbRide(
                            featureEnabled,
                            hasAssignedRequest,
                            hasActiveTransportState,
                            laneIsSuppressed,
                            pathCanReplan);
                        bool expected = featureEnabled
                            && !hasAssignedRequest
                            && !hasActiveTransportState
                            && laneIsSuppressed
                            && pathCanReplan;
                        Equal(expected, actual);
                        if (actual)
                        {
                            eligibleStates++;
                        }
                    }
                }
            }
        }
    }

    Equal(1, eligibleStates);
}

static void VerifyCatchmentReconcileSignals()
{
    Equal(
        true,
        TaxiStandPolicy.ShouldReconcileCatchments(new CatchmentReconcileObservation(
            Initialized: false,
            SettingsChanged: false,
            StandTopologyChanged: false,
            LaneStructureChanged: false,
            LaneGeometryChanged: false,
            TaxiAvailabilityPassApplied: false,
            PeriodicSafetyAuditDue: false)));

    for (int signal = 0; signal < 5; signal++)
    {
        var observation = new CatchmentReconcileObservation(
            Initialized: true,
            SettingsChanged: signal == 0,
            StandTopologyChanged: signal == 1,
            LaneStructureChanged: signal == 2,
            LaneGeometryChanged: signal == 3,
            TaxiAvailabilityPassApplied: signal == 4,
            PeriodicSafetyAuditDue: false);
        Equal(true, TaxiStandPolicy.ShouldReconcileCatchments(observation));
    }

    Equal(
        false,
        TaxiStandPolicy.ShouldReconcileCatchments(new CatchmentReconcileObservation(
            Initialized: true,
            SettingsChanged: false,
            StandTopologyChanged: false,
            LaneStructureChanged: false,
            LaneGeometryChanged: false,
            TaxiAvailabilityPassApplied: false,
            PeriodicSafetyAuditDue: false)));
}

static void VerifyCatchmentReconcileSafetyAudit()
{
    var roadEditBeforeAudit = new CatchmentReconcileObservation(
        Initialized: true,
        SettingsChanged: false,
        StandTopologyChanged: false,
        LaneStructureChanged: false,
        LaneGeometryChanged: true,
        TaxiAvailabilityPassApplied: false,
        PeriodicSafetyAuditDue: false);
    Equal(true, TaxiStandPolicy.ShouldReconcileCatchments(roadEditBeforeAudit));

    var auditOnly = roadEditBeforeAudit with
    {
        LaneGeometryChanged = false,
        PeriodicSafetyAuditDue = true,
    };
    Equal(true, TaxiStandPolicy.ShouldReconcileCatchments(auditOnly));
}

static void VerifyPersistentSchemaVersion()
{
    Equal(false, PersistentStatePolicy.IsSupportedVersion(0));
    Equal(true, PersistentStatePolicy.IsSupportedVersion(1));
    Equal(false, PersistentStatePolicy.IsSupportedVersion(2));
    Equal(false, PersistentStatePolicy.IsSupportedVersion(byte.MaxValue));
}

static void VerifyLaneBaselineOwnership()
{
    Equal(true, PersistentStatePolicy.IsValidLaneBaseline(1, 25));
    Equal(false, PersistentStatePolicy.IsValidLaneBaseline(0, 25));
    Equal(false, PersistentStatePolicy.IsValidLaneBaseline(2, 25));
    Equal(false, PersistentStatePolicy.IsValidLaneBaseline(1, 0));

    Equal(true, PersistentStatePolicy.ShouldRestoreLaneAvailability(1, 25, 0));
    Equal(false, PersistentStatePolicy.ShouldRestoreLaneAvailability(1, 25, 10));
    Equal(false, PersistentStatePolicy.ShouldRestoreLaneAvailability(2, 25, 0));
    Equal(false, PersistentStatePolicy.ShouldRestoreLaneAvailability(1, 0, 0));
}

static void VerifyFeeBaselineOwnership()
{
    Equal(true, PersistentStatePolicy.IsValidFeeBaseline(1, 100, 250));
    Equal(false, PersistentStatePolicy.IsValidFeeBaseline(0, 100, 250));
    Equal(false, PersistentStatePolicy.IsValidFeeBaseline(2, 100, 250));
    Equal(false, PersistentStatePolicy.IsValidFeeBaseline(1, 0, 250));
    Equal(false, PersistentStatePolicy.IsValidFeeBaseline(1, 100, 100));
    Equal(false, PersistentStatePolicy.IsValidFeeBaseline(1, 250, 100));

    Equal(true, PersistentStatePolicy.ShouldRestoreStandFee(1, 250, 100, 250));
    Equal(false, PersistentStatePolicy.ShouldRestoreStandFee(1, 175, 100, 250));
    Equal(false, PersistentStatePolicy.ShouldRestoreStandFee(2, 250, 100, 250));
    Equal(false, PersistentStatePolicy.ShouldRestoreStandFee(1, 100, 100, 100));
}

static void VerifyPersistentWireOrder()
{
    TaxiLaneAvailabilityBaseline lane = TaxiLaneAvailabilityBaseline.Create(25);
    TaxiStandFeeBaseline fee = TaxiStandFeeBaseline.Create(100, 250);

    TokenWriter laneWriter = new();
    lane.Serialize(laneWriter);
    EqualTokens(
        laneWriter.Tokens,
        new SerializedToken(typeof(byte), (byte)1),
        new SerializedToken(typeof(ushort), (ushort)25));
    TaxiLaneAvailabilityBaseline laneCopy = default;
    laneCopy.Deserialize(new TokenReader(laneWriter.Tokens));
    Equal(lane.SerializedVersion, laneCopy.SerializedVersion);
    Equal(lane.OriginalAvailability, laneCopy.OriginalAvailability);

    TokenWriter feeWriter = new();
    fee.Serialize(feeWriter);
    EqualTokens(
        feeWriter.Tokens,
        new SerializedToken(typeof(byte), (byte)1),
        new SerializedToken(typeof(ushort), (ushort)100),
        new SerializedToken(typeof(ushort), (ushort)250));
    TaxiStandFeeBaseline feeCopy = default;
    feeCopy.Deserialize(new TokenReader(feeWriter.Tokens));
    Equal(fee.SerializedVersion, feeCopy.SerializedVersion);
    Equal(fee.BaseFee, feeCopy.BaseFee);
    Equal(fee.LastAppliedFee, feeCopy.LastAppliedFee);

}

static void VerifyUnsupportedVersionRoundTrip()
{
    var lane = new TaxiLaneAvailabilityBaseline
    {
        SerializedVersion = 2,
        OriginalAvailability = 25,
    };
    TokenWriter laneWriter = new();
    lane.Serialize(laneWriter);
    TaxiLaneAvailabilityBaseline laneCopy = default;
    laneCopy.Deserialize(new TokenReader(laneWriter.Tokens));
    Equal((byte)2, laneCopy.SerializedVersion);
    Equal((ushort)25, laneCopy.OriginalAvailability);
    Equal(false, PersistentStatePolicy.IsValidLaneBaseline(
        laneCopy.SerializedVersion,
        laneCopy.OriginalAvailability));

    var fee = new TaxiStandFeeBaseline
    {
        SerializedVersion = byte.MaxValue,
        BaseFee = 100,
        LastAppliedFee = 250,
    };
    TokenWriter feeWriter = new();
    fee.Serialize(feeWriter);
    TaxiStandFeeBaseline feeCopy = default;
    feeCopy.Deserialize(new TokenReader(feeWriter.Tokens));
    Equal(byte.MaxValue, feeCopy.SerializedVersion);
    Equal((ushort)100, feeCopy.BaseFee);
    Equal((ushort)250, feeCopy.LastAppliedFee);
    Equal(false, PersistentStatePolicy.IsValidFeeBaseline(
        feeCopy.SerializedVersion,
        feeCopy.BaseFee,
        feeCopy.LastAppliedFee));

    List<SerializedToken> sequentialTokens = new();
    sequentialTokens.AddRange(laneWriter.Tokens);
    sequentialTokens.AddRange(feeWriter.Tokens);
    TokenReader sequentialReader = new(sequentialTokens);

    TaxiLaneAvailabilityBaseline sequentialLane = default;
    sequentialLane.Deserialize(sequentialReader);
    Equal(2, sequentialReader.Position);
    Equal(3, sequentialReader.Remaining);

    TaxiStandFeeBaseline sequentialFee = default;
    sequentialFee.Deserialize(sequentialReader);
    Equal(5, sequentialReader.Position);
    Equal(0, sequentialReader.Remaining);
    Equal((byte)2, sequentialLane.SerializedVersion);
    Equal(byte.MaxValue, sequentialFee.SerializedVersion);
}

static void VerifyTruncatedComponentReads()
{
    var lane = new TaxiLaneAvailabilityBaseline
    {
        SerializedVersion = 2,
        OriginalAvailability = 99,
    };
    Throws<InvalidDataException>(() => lane.Deserialize(new TokenReader(new[]
    {
        new SerializedToken(typeof(byte), (byte)1),
    })));
    Equal((byte)2, lane.SerializedVersion);
    Equal((ushort)99, lane.OriginalAvailability);

    var fee = new TaxiStandFeeBaseline
    {
        SerializedVersion = 2,
        BaseFee = 90,
        LastAppliedFee = 200,
    };
    Throws<InvalidDataException>(() => fee.Deserialize(new TokenReader(new[]
    {
        new SerializedToken(typeof(byte), (byte)1),
        new SerializedToken(typeof(ushort), (ushort)100),
    })));
    Equal((byte)2, fee.SerializedVersion);
    Equal((ushort)90, fee.BaseFee);
    Equal((ushort)200, fee.LastAppliedFee);

}

static void EqualTokens(
    IReadOnlyList<SerializedToken> actual,
    params SerializedToken[] expected)
{
    Equal(expected.Length, actual.Count);
    for (int i = 0; i < expected.Length; i++)
    {
        Equal(expected[i], actual[i]);
    }
}

static void Throws<TException>(Action action)
    where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}

static void VerifyFeeInvariants()
{
    ushort[] baseFees = { 1, 100, 10_000, ushort.MaxValue };
    int[] softLimits = { 0, 1, 12, 100 };
    int[] hardLimits = { 2, 30, 200 };
    int[] markups = { 0, 25, 150, 400 };

    foreach (ushort baseFee in baseFees)
    {
        foreach (int softLimit in softLimits)
        {
            foreach (int hardLimit in hardLimits)
            {
                foreach (int markup in markups)
                {
                    ushort previous = baseFee;
                    for (int waiting = 0; waiting <= 250; waiting++)
                    {
                        ushort actual = TaxiStandPolicy.ComputeCrowdingFee(
                            baseFee,
                            waiting,
                            softLimit,
                            hardLimit,
                            markup);
                        if (actual < baseFee)
                        {
                            throw new InvalidOperationException(
                                $"Fee {actual} fell below base {baseFee} for queue {waiting}.");
                        }

                        if (actual < previous)
                        {
                            throw new InvalidOperationException(
                                $"Fee decreased from {previous} to {actual} as the queue grew to {waiting}.");
                        }

                        previous = actual;
                    }
                }
            }
        }
    }
}

static void VerifyStandSelectionSafety()
{
    var options = new[]
    {
        StandRoute(1, RouteProbeStatus.Unreachable, token: 7, topology: 10, cost: 1),
        StandRoute(2, RouteProbeStatus.Reachable, token: 7, topology: 9, cost: 1),
        StandRoute(3, RouteProbeStatus.Reachable, token: 7, topology: 10, cost: 100),
        StandRoute(4, RouteProbeStatus.Reachable, token: 7, topology: 10, cost: -1),
        StandRoute(5, RouteProbeStatus.Reachable, token: 6, topology: 10, cost: 1),
    };

    StandSelection result = StandAssignmentPolicy.SelectBestReachableStand(
        options,
        expectedOperationToken: 7,
        currentTopologyVersion: 10,
        excludedStandId: 0,
        overloadPassengerThreshold: 12);
    Equal(true, result.Found);
    Equal((ulong)3, result.Option.StandId);
}

static void VerifyStandSelectionOrder()
{
    var options = new[]
    {
        StandRoute(20, RouteProbeStatus.Reachable, token: 1, topology: 7, cost: 1, waiting: 50),
        StandRoute(30, RouteProbeStatus.Reachable, token: 1, topology: 7, cost: 100, waiting: 2),
        StandRoute(10, RouteProbeStatus.Reachable, token: 1, topology: 7, cost: 100, waiting: 2),
    };

    StandSelection result = StandAssignmentPolicy.SelectBestReachableStand(
        options,
        expectedOperationToken: 1,
        currentTopologyVersion: 7,
        excludedStandId: 0,
        overloadPassengerThreshold: 12);
    Equal((ulong)10, result.Option.StandId);

    StandSelection excluded = StandAssignmentPolicy.SelectBestReachableStand(
        options,
        expectedOperationToken: 1,
        currentTopologyVersion: 7,
        excludedStandId: 10,
        overloadPassengerThreshold: 12);
    Equal((ulong)30, excluded.Option.StandId);
}

static void VerifyCitizenAssignmentLifecycle()
{
    CitizenStandPolicyConfig config = CitizenStandPolicyConfig.Default;
    CitizenStandObservation observation = CitizenObservation(now: 10);
    CitizenStandDecision probe = StandAssignmentPolicy.Advance(
        default,
        observation,
        Array.Empty<StandRouteOption>(),
        config);
    Equal(CitizenStandPhase.Probing, probe.NextState.Phase);
    Equal(CitizenStandCommand.ProbeWalkingRoutes, probe.Command);

    var routes = new[]
    {
        StandRoute(
            44,
            RouteProbeStatus.Reachable,
            probe.OperationToken,
            topology: 7,
            cost: 80),
    };
    CitizenStandDecision commit = StandAssignmentPolicy.Advance(
        probe.NextState,
        observation with
        {
            NowTick = 11,
            RouteProbeComplete = true,
            RouteProbeOperationToken = probe.OperationToken,
        },
        routes,
        config);
    Equal(CitizenStandPhase.CommitPending, commit.NextState.Phase);
    Equal(CitizenStandCommand.CommitWalkingPath, commit.Command);
    Equal((ulong)44, commit.TargetStandId);

    CitizenStandDecision walking = StandAssignmentPolicy.Advance(
        commit.NextState,
        observation with
        {
            NowTick = 12,
            HasCurbTaxiIntent = false,
            TargetStillValid = true,
            LastApplyOperationToken = commit.OperationToken,
            LastApplyStatus = AssignmentApplyStatus.Applied,
        },
        routes,
        config);
    Equal(CitizenStandPhase.Walking, walking.NextState.Phase);
    Equal(true, walking.NextState.OwnsCommittedTrip);
    Equal(CitizenStandDecisionReason.CommitApplied, walking.Reason);

    CitizenStandDecision handoffRequest = StandAssignmentPolicy.Advance(
        walking.NextState,
        observation with
        {
            NowTick = 13,
            HasCurbTaxiIntent = false,
            TargetReached = true,
            TargetStillValid = true,
        },
        routes,
        config);
    Equal(CitizenStandPhase.HandoffPending, handoffRequest.NextState.Phase);
    Equal(CitizenStandCommand.HandOffAtStand, handoffRequest.Command);
    Equal((ulong)44, handoffRequest.TargetStandId);

    CitizenStandDecision handoff = StandAssignmentPolicy.Advance(
        handoffRequest.NextState,
        observation with
        {
            NowTick = 14,
            HasCurbTaxiIntent = false,
            LastApplyOperationToken = handoffRequest.OperationToken,
            LastApplyStatus = AssignmentApplyStatus.Applied,
        },
        routes,
        config);
    Equal(CitizenStandPhase.Unmanaged, handoff.NextState.Phase);
    Equal(CitizenStandDecisionReason.StandReached, handoff.Reason);
}

static void VerifyCitizenArrivalInvalidation()
{
    CitizenStandState state = CitizenState(
        CitizenStandPhase.Walking,
        target: 44,
        operationToken: 3,
        deadline: 2_048,
        ownsCommitted: true);

    foreach (bool targetValid in new[] { false, true })
    {
        foreach (bool pathFailed in new[] { false, true })
        {
            CitizenStandDecision result = StandAssignmentPolicy.Advance(
                state,
                CitizenObservation(now: 100) with
                {
                    HasCurbTaxiIntent = false,
                    TargetReached = true,
                    TargetStillValid = targetValid,
                    PathFailed = pathFailed,
                },
                Array.Empty<StandRouteOption>(),
                CitizenStandPolicyConfig.Default);

            bool mayHandOff = targetValid && !pathFailed;
            Equal(
                mayHandOff ? CitizenStandCommand.HandOffAtStand : CitizenStandCommand.ClearModPathAndProbe,
                result.Command);
            Equal(
                mayHandOff ? CitizenStandPhase.HandoffPending : CitizenStandPhase.Probing,
                result.NextState.Phase);
            Equal(
                mayHandOff,
                StandAssignmentPolicy.IsCommandCurrent(
                    result.NextState, CitizenStandCommand.HandOffAtStand, result.OperationToken));
            Equal(true, result.NextState.OwnsCommittedTrip);
            if (!mayHandOff)
            {
                Equal((ulong)44, result.NextState.LastFailedStandId);
                Equal((byte)1, result.NextState.Attempts);
            }
        }
    }
}

static void VerifyCitizenOwnershipGuard()
{
    CitizenStandState state = CitizenState(
        CitizenStandPhase.Walking,
        target: 9,
        deadline: 100,
        ownsCommitted: true);
    CitizenStandPolicyConfig config = CitizenStandPolicyConfig.Default;
    CitizenStandDecision assigned = StandAssignmentPolicy.Advance(
        state,
        CitizenObservation(now: 20) with { HasAssignedRideRequest = true },
        Array.Empty<StandRouteOption>(),
        config);
    Equal(CitizenStandCommand.PreserveVanilla, assigned.Command);
    Equal(CitizenStandPhase.Unmanaged, assigned.NextState.Phase);

    CitizenStandDecision occupied = StandAssignmentPolicy.Advance(
        state,
        CitizenObservation(now: 20) with { IsInVehicle = true },
        Array.Empty<StandRouteOption>(),
        config);
    Equal(CitizenStandCommand.PreserveVanilla, occupied.Command);
    Equal(CitizenStandPhase.Unmanaged, occupied.NextState.Phase);
}

static void VerifyCitizenAlternateRecovery()
{
    CitizenStandState pending = CitizenState(
        CitizenStandPhase.CommitPending,
        target: 1,
        operationToken: 2,
        deadline: 100);
    CitizenStandPolicyConfig config = CitizenStandPolicyConfig.Default;
    CitizenStandObservation observation = CitizenObservation(now: 20) with
    {
        TargetStillValid = true,
        LastApplyOperationToken = 2,
        LastApplyStatus = AssignmentApplyStatus.Rejected,
    };
    CitizenStandDecision recovery = StandAssignmentPolicy.Advance(
        pending,
        observation,
        Array.Empty<StandRouteOption>(),
        config);
    Equal(CitizenStandPhase.Probing, recovery.NextState.Phase);
    Equal((ulong)1, recovery.NextState.LastFailedStandId);
    Equal((byte)1, recovery.NextState.Attempts);

    var routes = new[]
    {
        StandRoute(1, RouteProbeStatus.Reachable, recovery.OperationToken, topology: 7, cost: 1),
        StandRoute(2, RouteProbeStatus.Reachable, recovery.OperationToken, topology: 7, cost: 2),
    };
    CitizenStandDecision alternate = StandAssignmentPolicy.Advance(
        recovery.NextState,
        observation with
        {
            NowTick = 21,
            LastApplyStatus = AssignmentApplyStatus.None,
            RouteProbeComplete = true,
            RouteProbeOperationToken = recovery.OperationToken,
        },
        routes,
        config);
    Equal((ulong)2, alternate.TargetStandId);
}

static void VerifyCitizenTokenCorrelation()
{
    CitizenStandState probing = CitizenState(
        CitizenStandPhase.Probing,
        operationToken: 10,
        deadline: 100);
    CitizenStandDecision incomplete = StandAssignmentPolicy.Advance(
        probing,
        CitizenObservation(now: 19),
        new[] { StandRoute(3, RouteProbeStatus.Reachable, token: 10, topology: 7, cost: 1) },
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.Probing, incomplete.NextState.Phase);
    Equal(CitizenStandDecisionReason.AwaitingProbe, incomplete.Reason);

    CitizenStandObservation staleProbe = CitizenObservation(now: 20) with
    {
        RouteProbeComplete = true,
        RouteProbeOperationToken = 9,
    };
    CitizenStandDecision awaitingProbe = StandAssignmentPolicy.Advance(
        probing,
        staleProbe,
        new[] { StandRoute(4, RouteProbeStatus.Reachable, token: 9, topology: 7, cost: 1) },
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.Probing, awaitingProbe.NextState.Phase);
    Equal(CitizenStandDecisionReason.AwaitingProbe, awaitingProbe.Reason);

    CitizenStandState pending = CitizenState(
        CitizenStandPhase.CommitPending,
        target: 4,
        operationToken: 11,
        deadline: 100);
    CitizenStandDecision awaitingCommit = StandAssignmentPolicy.Advance(
        pending,
        CitizenObservation(now: 20) with
        {
            LastApplyOperationToken = 10,
            LastApplyStatus = AssignmentApplyStatus.Applied,
        },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.CommitPending, awaitingCommit.NextState.Phase);
    Equal(CitizenStandDecisionReason.AwaitingCommit, awaitingCommit.Reason);
}

static void VerifyCitizenCrossTripTokens()
{
    CitizenStandState oldTrip = CitizenState(
        CitizenStandPhase.CommitPending,
        target: 4,
        operationToken: 12,
        deadline: 100);
    CitizenStandDecision released = StandAssignmentPolicy.Advance(
        oldTrip,
        CitizenObservation(now: 20) with { HasAssignedRideRequest = true },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.Unmanaged, released.NextState.Phase);
    Equal((uint)13, released.NextState.OperationToken);

    CitizenStandDecision nextTrip = StandAssignmentPolicy.Advance(
        released.NextState,
        CitizenObservation(now: 21),
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal((uint)14, nextTrip.OperationToken);

    CitizenStandDecision stale = StandAssignmentPolicy.Advance(
        nextTrip.NextState,
        CitizenObservation(now: 22) with
        {
            RouteProbeComplete = true,
            RouteProbeOperationToken = 1,
        },
        new[] { StandRoute(9, RouteProbeStatus.Reachable, token: 1, topology: 7, cost: 1) },
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.Probing, stale.NextState.Phase);
    Equal(CitizenStandDecisionReason.AwaitingProbe, stale.Reason);
}

static void VerifyCitizenAppliedInvalidation()
{
    CitizenStandState pending = CitizenState(
        CitizenStandPhase.CommitPending,
        target: 4,
        operationToken: 8,
        deadline: 100);
    CitizenStandObservation applied = CitizenObservation(now: 20) with
    {
        HasCurbTaxiIntent = false,
        LastApplyOperationToken = 8,
        LastApplyStatus = AssignmentApplyStatus.Applied,
    };

    CitizenStandDecision topologyChanged = StandAssignmentPolicy.Advance(
        pending,
        applied with { TopologyVersion = 9 },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandCommand.ClearModPathAndProbe, topologyChanged.Command);
    Equal(true, topologyChanged.NextState.OwnsCommittedTrip);

    CitizenStandDecision targetInvalid = StandAssignmentPolicy.Advance(
        pending,
        applied with { TargetStillValid = false },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandCommand.ClearModPathAndPreserveVanilla, targetInvalid.Command);
    Equal(CitizenStandPhase.CleanupPending, targetInvalid.NextState.Phase);
    Equal(true, targetInvalid.NextState.OwnsCommittedTrip);
}

static void VerifyCitizenCommandPreconditions()
{
    CitizenStandState pending = CitizenState(
        CitizenStandPhase.CommitPending,
        target: 4,
        operationToken: 11,
        deadline: 20);
    Equal(
        true,
        StandAssignmentPolicy.IsCommandCurrent(
            pending,
            CitizenStandCommand.CommitWalkingPath,
            operationToken: 11));
    Equal(
        false,
        StandAssignmentPolicy.IsCommandCurrent(
            pending,
            CitizenStandCommand.CommitWalkingPath,
            operationToken: 10));

    CitizenStandDecision timeoutCleanup = StandAssignmentPolicy.Advance(
        pending,
        CitizenObservation(now: 20),
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.CleanupPending, timeoutCleanup.NextState.Phase);
    Equal(CitizenStandCommand.ClearModPathAndPreserveVanilla, timeoutCleanup.Command);
    Equal(CitizenStandDecisionReason.CommitTimedOut, timeoutCleanup.Reason);
    Equal(
        false,
        StandAssignmentPolicy.IsCommandCurrent(
            timeoutCleanup.NextState,
            CitizenStandCommand.CommitWalkingPath,
            operationToken: 11));
    Equal(
        true,
        StandAssignmentPolicy.IsCommandCurrent(
            timeoutCleanup.NextState,
            timeoutCleanup.Command,
            timeoutCleanup.OperationToken));

    CitizenStandDecision vanillaRelease = StandAssignmentPolicy.Advance(
        pending,
        CitizenObservation(now: 19) with { HasAssignedRideRequest = true },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.Unmanaged, vanillaRelease.NextState.Phase);
    Equal((uint)12, vanillaRelease.OperationToken);
    Equal(
        false,
        StandAssignmentPolicy.IsCommandCurrent(
            vanillaRelease.NextState,
            CitizenStandCommand.CommitWalkingPath,
            operationToken: 11));

    CitizenStandDecision topologyCleanup = StandAssignmentPolicy.Advance(
        pending,
        CitizenObservation(now: 19) with { TopologyVersion = 8 },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.CleanupPending, topologyCleanup.NextState.Phase);
    Equal(CitizenStandDecisionReason.TopologyChanged, topologyCleanup.Reason);
    Equal(
        false,
        StandAssignmentPolicy.IsCommandCurrent(
            topologyCleanup.NextState,
            CitizenStandCommand.CommitWalkingPath,
            operationToken: 11));

    CitizenStandState handoff = CitizenState(
        CitizenStandPhase.HandoffPending,
        target: 4,
        operationToken: 30,
        deadline: 40,
        ownsCommitted: true);
    Equal(
        true,
        StandAssignmentPolicy.IsCommandCurrent(
            handoff,
            CitizenStandCommand.HandOffAtStand,
            operationToken: 30));

    CitizenStandDecision invalidTargetCleanup = StandAssignmentPolicy.Advance(
        handoff,
        CitizenObservation(now: 20) with
        {
            HasCurbTaxiIntent = false,
            TargetStillValid = false,
        },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.CleanupPending, invalidTargetCleanup.NextState.Phase);
    Equal(CitizenStandDecisionReason.TargetInvalid, invalidTargetCleanup.Reason);
    Equal(
        false,
        StandAssignmentPolicy.IsCommandCurrent(
            invalidTargetCleanup.NextState,
            CitizenStandCommand.HandOffAtStand,
            operationToken: 30));

    CitizenStandDecision handoffTopologyCleanup = StandAssignmentPolicy.Advance(
        handoff,
        CitizenObservation(now: 20) with
        {
            HasCurbTaxiIntent = false,
            TopologyVersion = 8,
        },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.CleanupPending, handoffTopologyCleanup.NextState.Phase);
    Equal(CitizenStandDecisionReason.TopologyChanged, handoffTopologyCleanup.Reason);
    Equal(
        false,
        StandAssignmentPolicy.IsCommandCurrent(
            handoffTopologyCleanup.NextState,
            CitizenStandCommand.HandOffAtStand,
            operationToken: 30));

    CitizenStandDecision handoffTimeout = StandAssignmentPolicy.Advance(
        handoff,
        CitizenObservation(now: 40) with { HasCurbTaxiIntent = false },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.CleanupPending, handoffTimeout.NextState.Phase);
    Equal(CitizenStandDecisionReason.HandoffTimedOut, handoffTimeout.Reason);
    Equal(
        false,
        StandAssignmentPolicy.IsCommandCurrent(
            handoffTimeout.NextState,
            CitizenStandCommand.HandOffAtStand,
            operationToken: 30));

    CitizenStandDecision rejectedHandoff = StandAssignmentPolicy.Advance(
        handoff,
        CitizenObservation(now: 20) with
        {
            HasCurbTaxiIntent = false,
            LastApplyOperationToken = 30,
            LastApplyStatus = AssignmentApplyStatus.Rejected,
        },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.Probing, rejectedHandoff.NextState.Phase);
    Equal(CitizenStandCommand.ClearModPathAndProbe, rejectedHandoff.Command);
    Equal(CitizenStandDecisionReason.AlternateProbeStarted, rejectedHandoff.Reason);

    CitizenStandDecision staleWorldHandoff = StandAssignmentPolicy.Advance(
        handoff,
        CitizenObservation(now: 20) with
        {
            WorldEpoch = 2,
            HasCurbTaxiIntent = false,
            LastApplyOperationToken = 30,
            LastApplyStatus = AssignmentApplyStatus.Applied,
        },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.CleanupPending, staleWorldHandoff.NextState.Phase);
    Equal(CitizenStandDecisionReason.WorldChanged, staleWorldHandoff.Reason);
    Equal(
        false,
        StandAssignmentPolicy.IsCommandCurrent(
            staleWorldHandoff.NextState,
            CitizenStandCommand.HandOffAtStand,
            operationToken: 30));
}

static void VerifyCitizenRetryLimit()
{
    CitizenStandState state = CitizenState(
        CitizenStandPhase.Probing,
        attempts: 1,
        deadline: 100);
    CitizenStandPolicyConfig config = CitizenStandPolicyConfig.Default with
    {
        MaximumAttempts = 2,
        FailOpenCooldownTicks = 50,
    };
    CitizenStandObservation observation = CitizenObservation(now: 20) with
    {
        RouteProbeComplete = true,
        RouteProbeOperationToken = state.OperationToken,
    };
    CitizenStandDecision cooldown = StandAssignmentPolicy.Advance(
        state,
        observation,
        Array.Empty<StandRouteOption>(),
        config);
    Equal(CitizenStandPhase.FailOpenCooldown, cooldown.NextState.Phase);
    Equal(CitizenStandCommand.PreserveVanilla, cooldown.Command);
    Equal((long)70, cooldown.NextState.CooldownUntilTick);

    CitizenStandDecision stillCooling = StandAssignmentPolicy.Advance(
        cooldown.NextState,
        observation with { NowTick = 69 },
        Array.Empty<StandRouteOption>(),
        config);
    Equal(CitizenStandDecisionReason.CooldownActive, stillCooling.Reason);
}

static void VerifyCitizenPathFailureRecovery()
{
    CitizenStandState state = CitizenState(
        CitizenStandPhase.Walking,
        target: 4,
        deadline: 100,
        ownsCommitted: true);
    CitizenStandObservation observation = CitizenObservation(now: 20) with
    {
        TargetStillValid = true,
        PathFailed = true,
        HasCurbTaxiIntent = false,
    };
    CitizenStandDecision recovery = StandAssignmentPolicy.Advance(
        state,
        observation,
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandCommand.ClearModPathAndProbe, recovery.Command);
    Equal(CitizenStandPhase.Probing, recovery.NextState.Phase);
    Equal((ulong)4, recovery.NextState.LastFailedStandId);
    Equal(true, recovery.NextState.OwnsCommittedTrip);

    CitizenStandDecision alternate = StandAssignmentPolicy.Advance(
        recovery.NextState,
        observation with
        {
            NowTick = 21,
            PathFailed = false,
            RouteProbeComplete = true,
            RouteProbeOperationToken = recovery.OperationToken,
        },
        new[]
        {
            StandRoute(
                5,
                RouteProbeStatus.Reachable,
                recovery.OperationToken,
                topology: 7,
                cost: 3),
        },
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.CommitPending, alternate.NextState.Phase);
    Equal((ulong)5, alternate.TargetStandId);
}

static void VerifyCitizenFinalFailureCleanup()
{
    CitizenStandState state = CitizenState(
        CitizenStandPhase.Walking,
        target: 4,
        attempts: 2,
        deadline: 100,
        ownsCommitted: true);
    CitizenStandPolicyConfig config = CitizenStandPolicyConfig.Default with
    {
        MaximumAttempts = 3,
    };
    CitizenStandDecision decision = StandAssignmentPolicy.Advance(
        state,
        CitizenObservation(now: 20) with
        {
            HasCurbTaxiIntent = false,
            PathFailed = true,
            TargetStillValid = true,
        },
        Array.Empty<StandRouteOption>(),
        config);
    Equal(CitizenStandPhase.CleanupPending, decision.NextState.Phase);
    Equal(CitizenStandCommand.ClearModPathAndPreserveVanilla, decision.Command);
    Equal(true, decision.NextState.OwnsCommittedTrip);

    CitizenStandDecision acknowledged = StandAssignmentPolicy.Advance(
        decision.NextState,
        CitizenObservation(now: 21) with
        {
            HasCurbTaxiIntent = false,
            LastApplyOperationToken = decision.OperationToken,
            LastApplyStatus = AssignmentApplyStatus.Applied,
        },
        Array.Empty<StandRouteOption>(),
        config);
    Equal(CitizenStandPhase.FailOpenCooldown, acknowledged.NextState.Phase);
    Equal(false, acknowledged.NextState.OwnsCommittedTrip);
}

static void VerifyCitizenOwnedRetryCleanup()
{
    CitizenStandPolicyConfig config = CitizenStandPolicyConfig.Default with
    {
        MaximumAttempts = 3,
    };
    CitizenStandState ownedProbe = CitizenState(
        CitizenStandPhase.Probing,
        operationToken: 5,
        attempts: 2,
        deadline: 100,
        ownsCommitted: true);
    CitizenStandDecision probeFailure = StandAssignmentPolicy.Advance(
        ownedProbe,
        CitizenObservation(now: 20) with
        {
            HasCurbTaxiIntent = false,
            RouteProbeComplete = true,
            RouteProbeOperationToken = 5,
        },
        Array.Empty<StandRouteOption>(),
        config);
    Equal(CitizenStandCommand.ClearModPathAndPreserveVanilla, probeFailure.Command);

    CitizenStandState ownedCommit = CitizenState(
        CitizenStandPhase.CommitPending,
        target: 9,
        operationToken: 6,
        attempts: 2,
        deadline: 100,
        ownsCommitted: true);
    CitizenStandDecision commitFailure = StandAssignmentPolicy.Advance(
        ownedCommit,
        CitizenObservation(now: 20) with
        {
            HasCurbTaxiIntent = false,
            LastApplyOperationToken = 6,
            LastApplyStatus = AssignmentApplyStatus.Rejected,
        },
        Array.Empty<StandRouteOption>(),
        config);
    Equal(CitizenStandCommand.ClearModPathAndPreserveVanilla, commitFailure.Command);
}

static void VerifyCitizenCleanupAcknowledgement()
{
    CitizenStandState cleanup = CitizenState(
        CitizenStandPhase.CleanupPending,
        operationToken: 20,
        attempts: 3,
        deadline: 50,
        cooldownUntil: 100,
        ownsCommitted: true);
    CitizenStandDecision rejected = StandAssignmentPolicy.Advance(
        cleanup,
        CitizenObservation(now: 20) with
        {
            HasCurbTaxiIntent = false,
            LastApplyOperationToken = 20,
            LastApplyStatus = AssignmentApplyStatus.Rejected,
        },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.CleanupPending, rejected.NextState.Phase);
    Equal(CitizenStandCommand.ClearModPathAndPreserveVanilla, rejected.Command);
    Equal((uint)21, rejected.OperationToken);
    Equal(true, rejected.NextState.OwnsCommittedTrip);

    CitizenStandDecision lateOldAck = StandAssignmentPolicy.Advance(
        rejected.NextState,
        CitizenObservation(now: 21) with
        {
            HasCurbTaxiIntent = false,
            LastApplyOperationToken = 20,
            LastApplyStatus = AssignmentApplyStatus.Applied,
        },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.CleanupPending, lateOldAck.NextState.Phase);
    Equal(CitizenStandDecisionReason.AwaitingCleanup, lateOldAck.Reason);

    CitizenStandDecision delayedAck = StandAssignmentPolicy.Advance(
        rejected.NextState,
        CitizenObservation(now: 101) with
        {
            HasCurbTaxiIntent = false,
            LastApplyOperationToken = rejected.OperationToken,
            LastApplyStatus = AssignmentApplyStatus.Applied,
        },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.FailOpenCooldown, delayedAck.NextState.Phase);
    Equal((long)4_197, delayedAck.NextState.CooldownUntilTick);

    CitizenStandDecision cooling = StandAssignmentPolicy.Advance(
        delayedAck.NextState,
        CitizenObservation(now: 102),
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandDecisionReason.CooldownActive, cooling.Reason);
}

static void VerifyCitizenDisableCleanup()
{
    CitizenStandState walking = CitizenState(
        CitizenStandPhase.Walking,
        target: 4,
        operationToken: 8,
        deadline: 100,
        ownsCommitted: true);
    CitizenStandDecision cleanup = StandAssignmentPolicy.Advance(
        walking,
        CitizenObservation(now: 20) with
        {
            FeatureEnabled = false,
            HasCurbTaxiIntent = false,
        },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.CleanupPending, cleanup.NextState.Phase);
    Equal(CitizenStandCommand.ClearModPathAndPreserveVanilla, cleanup.Command);
    Equal(CitizenStandDecisionReason.FeatureDisabled, cleanup.Reason);

    CitizenStandState handoff = CitizenState(
        CitizenStandPhase.HandoffPending,
        target: 4,
        operationToken: 9,
        deadline: 10,
        ownsCommitted: true);
    CitizenStandDecision handoffCleanup = StandAssignmentPolicy.Advance(
        handoff,
        CitizenObservation(now: 20) with
        {
            FeatureEnabled = false,
            HasCurbTaxiIntent = false,
        },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.CleanupPending, handoffCleanup.NextState.Phase);
    Equal(CitizenStandCommand.ClearModPathAndPreserveVanilla, handoffCleanup.Command);
    Equal(CitizenStandDecisionReason.FeatureDisabled, handoffCleanup.Reason);
}

static void VerifyCitizenWorldAndTickSafety()
{
    CitizenStandState walking = CitizenState(
        CitizenStandPhase.Walking,
        target: 4,
        deadline: 100,
        ownsCommitted: true);
    CitizenStandDecision worldChange = StandAssignmentPolicy.Advance(
        walking,
        CitizenObservation(now: 20) with
        {
            WorldEpoch = 2,
            InProtectedCatchment = false,
            HasCurbTaxiIntent = false,
        },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.CleanupPending, worldChange.NextState.Phase);
    Equal(CitizenStandCommand.ClearModPathAndPreserveVanilla, worldChange.Command);
    Equal(CitizenStandDecisionReason.WorldChanged, worldChange.Reason);

    CitizenStandDecision secondWorldChange = StandAssignmentPolicy.Advance(
        worldChange.NextState,
        CitizenObservation(now: 21) with
        {
            WorldEpoch = 3,
            InProtectedCatchment = false,
            HasCurbTaxiIntent = false,
        },
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal(CitizenStandPhase.CleanupPending, secondWorldChange.NextState.Phase);
    Equal(CitizenStandCommand.ClearModPathAndPreserveVanilla, secondWorldChange.Command);
    Equal(CitizenStandDecisionReason.WorldChanged, secondWorldChange.Reason);
    Equal(true, secondWorldChange.OperationToken != worldChange.OperationToken);

    CitizenStandState tokenAtMaximum = CitizenState(
        CitizenStandPhase.Unmanaged,
        operationToken: uint.MaxValue);
    CitizenStandDecision saturated = StandAssignmentPolicy.Advance(
        tokenAtMaximum,
        CitizenObservation(now: long.MaxValue),
        Array.Empty<StandRouteOption>(),
        CitizenStandPolicyConfig.Default);
    Equal((uint)1, saturated.OperationToken);
    Equal(long.MaxValue, saturated.NextState.DeadlineTick);
}

static void VerifyAdmissionLimitBoundaries()
{
    Equal(false, TaxiStandAdmissionPolicy.IsSupportedLimit(int.MinValue));
    Equal(false, TaxiStandAdmissionPolicy.IsSupportedLimit(0));
    Equal(true, TaxiStandAdmissionPolicy.IsSupportedLimit(1));
    Equal(true, TaxiStandAdmissionPolicy.IsSupportedLimit(20));
    Equal(false, TaxiStandAdmissionPolicy.IsSupportedLimit(21));
    Equal(false, TaxiStandAdmissionPolicy.IsSupportedLimit(int.MaxValue));
    Equal(8, TaxiStandAdmissionPolicy.MaximumConsecutiveDeferrals);
}

static void VerifyAdmissionDispatcherOpportunities()
{
    for (uint currentGroup = 0; currentGroup <= TaxiStandAdmissionPolicy.DispatcherGroupMask; currentGroup++)
    {
        uint expectedNext = (currentGroup + 4u) & 0xFu;
        for (uint subFrame = 0; subFrame < 16u; subFrame++)
        {
            uint frame = (currentGroup << 4) + subFrame;
            Equal(currentGroup, TaxiStandAdmissionPolicy.GetCurrentDispatcherGroup(frame));
            Equal(expectedNext, TaxiStandAdmissionPolicy.GetNextDispatcherOpportunityGroup(frame));

            for (uint requestGroup = 0; requestGroup <= 0xFu; requestGroup++)
            {
                Equal(
                    requestGroup == expectedNext,
                    TaxiStandAdmissionPolicy.IsMatchingDispatcherOpportunity(
                        frame,
                        requestGroup));
            }

            Equal(
                false,
                TaxiStandAdmissionPolicy.IsMatchingDispatcherOpportunity(frame, 16u));
            Equal(
                false,
                TaxiStandAdmissionPolicy.IsMatchingDispatcherOpportunity(frame, uint.MaxValue));
        }
    }

    Equal(
        TaxiStandAdmissionPolicy.GetNextDispatcherOpportunityGroup(0u),
        TaxiStandAdmissionPolicy.GetNextDispatcherOpportunityGroup(256u));
}

static void VerifyAdmissionWarmupCycle()
{
    int remaining = TaxiStandAdmissionPolicy.InitialWarmupDispatcherOpportunities;
    Equal(TaxiStandAdmissionPolicy.DispatcherGroupCount, remaining);
    for (int opportunity = 0;
         opportunity < TaxiStandAdmissionPolicy.DispatcherGroupCount;
         opportunity++)
    {
        Equal(true, remaining > 0);
        remaining = TaxiStandAdmissionPolicy.ConsumeWarmupOpportunity(remaining);
        Equal(TaxiStandAdmissionPolicy.DispatcherGroupCount - opportunity - 1, remaining);
    }

    Equal(0, TaxiStandAdmissionPolicy.ConsumeWarmupOpportunity(remaining));
    Equal(0, TaxiStandAdmissionPolicy.ConsumeWarmupOpportunity(int.MinValue));
    Equal(
        TaxiStandAdmissionPolicy.DispatcherGroupCount - 1,
        TaxiStandAdmissionPolicy.ConsumeWarmupOpportunity(int.MaxValue));
}

static void VerifyAdmissionStandSupportTruthTable()
{
    int supported = 0;
    foreach (bool active in new[] { false, true })
    {
        foreach (bool allowsEntry in new[] { false, true })
        {
            foreach (bool taxi in new[] { false, true })
            {
                foreach (bool passenger in new[] { false, true })
                {
                    bool actual = TaxiStandAdmissionPolicy.IsSupportedActiveStand(
                        active,
                        allowsEntry,
                        taxi,
                        passenger);
                    bool expected = active && allowsEntry && taxi && passenger;
                    Equal(expected, actual);
                    if (actual)
                    {
                        supported++;
                    }
                }
            }
        }
    }

    Equal(1, supported);
}

static void VerifyAdmissionGuardTruthTable()
{
    int holds = 0;
    foreach (bool enabled in new[] { false, true })
    {
        foreach (int limit in new[] { 0, 4 })
        {
            foreach (int managed in new[] { 3, 4 })
            {
                foreach (bool opportunity in new[] { false, true })
                {
                    foreach (bool pristine in new[] { false, true })
                    {
                        TaxiStandAdmissionDecision decision =
                            TaxiStandAdmissionPolicy.Evaluate(AdmissionObservation(
                                enabled: enabled,
                                limit: limit,
                                managed: managed,
                                opportunity: opportunity,
                                pristine: pristine));

                        TaxiStandAdmissionAction expected = !enabled
                            || !TaxiStandAdmissionPolicy.IsSupportedLimit(limit)
                            || managed < limit
                                ? TaxiStandAdmissionAction.Reset
                                : !opportunity || !pristine
                                    ? TaxiStandAdmissionAction.Preserve
                                    : TaxiStandAdmissionAction.Hold;
                        Equal(expected, decision.Action);
                        if (decision.Action == TaxiStandAdmissionAction.Hold)
                        {
                            holds++;
                            Equal(1, decision.NextConsecutiveDeferrals);
                        }
                    }
                }
            }
        }
    }

    Equal(1, holds);
}

static void VerifyAdmissionWatchdogSequence()
{
    int deferrals = 0;
    for (int opportunity = 1;
         opportunity <= TaxiStandAdmissionPolicy.MaximumConsecutiveDeferrals;
         opportunity++)
    {
        TaxiStandAdmissionDecision held = TaxiStandAdmissionPolicy.Evaluate(
            AdmissionObservation(deferrals: deferrals));
        Equal(TaxiStandAdmissionAction.Hold, held.Action);
        Equal(opportunity, held.NextConsecutiveDeferrals);
        deferrals = held.NextConsecutiveDeferrals;
    }

    TaxiStandAdmissionDecision permit = TaxiStandAdmissionPolicy.Evaluate(
        AdmissionObservation(deferrals: deferrals));
    Equal(TaxiStandAdmissionAction.WatchdogPermit, permit.Action);
    Equal(0, permit.NextConsecutiveDeferrals);
    Equal(TaxiStandAdmissionDecisionReason.WatchdogThresholdReached, permit.Reason);
}

static void VerifyAdmissionWatchdogPeriodicity()
{
    int deferrals = 0;
    for (int cycle = 0; cycle < 3; cycle++)
    {
        for (int hold = 1;
             hold <= TaxiStandAdmissionPolicy.MaximumConsecutiveDeferrals;
             hold++)
        {
            TaxiStandAdmissionDecision held = TaxiStandAdmissionPolicy.Evaluate(
                AdmissionObservation(deferrals: deferrals));
            Equal(TaxiStandAdmissionAction.Hold, held.Action);
            Equal(hold, held.NextConsecutiveDeferrals);
            deferrals = held.NextConsecutiveDeferrals;
        }

        TaxiStandAdmissionDecision periodicPermit = TaxiStandAdmissionPolicy.Evaluate(
            AdmissionObservation(deferrals: deferrals));
        Equal(TaxiStandAdmissionAction.WatchdogPermit, periodicPermit.Action);
        Equal(0, periodicPermit.NextConsecutiveDeferrals);
        deferrals = periodicPermit.NextConsecutiveDeferrals;
    }

    TaxiStandAdmissionDecision reopened = TaxiStandAdmissionPolicy.Evaluate(
        AdmissionObservation(managed: 3, deferrals: 8));
    Equal(TaxiStandAdmissionAction.Reset, reopened.Action);
    Equal(0, reopened.NextConsecutiveDeferrals);
}

static void VerifyAdmissionRequestChange()
{
    TaxiStandAdmissionDecision changed = TaxiStandAdmissionPolicy.Evaluate(
        AdmissionObservation(sameRequest: false, deferrals: 7));
    Equal(TaxiStandAdmissionAction.Hold, changed.Action);
    Equal(1, changed.NextConsecutiveDeferrals);

    TaxiStandAdmissionDecision notYetEligible = TaxiStandAdmissionPolicy.Evaluate(
        AdmissionObservation(
            opportunity: false,
            sameRequest: false,
            deferrals: 7));
    Equal(TaxiStandAdmissionAction.Preserve, notYetEligible.Action);
    Equal(7, notYetEligible.NextConsecutiveDeferrals);

    int deferrals = changed.NextConsecutiveDeferrals;
    for (int opportunity = 1;
         opportunity < TaxiStandAdmissionPolicy.MaximumConsecutiveDeferrals;
         opportunity++)
    {
        TaxiStandAdmissionDecision held = TaxiStandAdmissionPolicy.Evaluate(
            AdmissionObservation(deferrals: deferrals));
        Equal(TaxiStandAdmissionAction.Hold, held.Action);
        deferrals = held.NextConsecutiveDeferrals;
    }

    TaxiStandAdmissionDecision replacementPermit = TaxiStandAdmissionPolicy.Evaluate(
        AdmissionObservation(deferrals: deferrals));
    Equal(TaxiStandAdmissionAction.WatchdogPermit, replacementPermit.Action);
    Equal(0, replacementPermit.NextConsecutiveDeferrals);
}

static void VerifyAdmissionRequestLifecycleReset()
{
    int resetCombinations = 0;
    foreach (bool hasState in new[] { false, true })
    {
        foreach (bool sameRequest in new[] { false, true })
        {
            foreach (bool live in new[] { false, true })
            {
                foreach (bool dispatched in new[] { false, true })
                {
                    foreach (bool pathInfo in new[] { false, true })
                    {
                        foreach (bool pathElements in new[] { false, true })
                        {
                            bool actual = TaxiStandAdmissionPolicy.ShouldResetTrackedRequest(
                                hasState,
                                sameRequest,
                                live,
                                dispatched,
                                pathInfo,
                                pathElements);
                            bool expected = hasState
                                && (!sameRequest
                                    || !live
                                    || dispatched
                                    || pathInfo
                                    || pathElements);
                            Equal(expected, actual);
                            if (actual)
                            {
                                resetCombinations++;
                            }
                        }
                    }
                }
            }
        }
    }

    Equal(31, resetCombinations);

    TaxiStandAdmissionDecision vanillaCooldownOrOtherBucket =
        TaxiStandAdmissionPolicy.Evaluate(
            AdmissionObservation(
                opportunity: false,
                deferrals: 8));
    Equal(TaxiStandAdmissionAction.Preserve, vanillaCooldownOrOtherBucket.Action);
    Equal(8, vanillaCooldownOrOtherBucket.NextConsecutiveDeferrals);
}

static void VerifyAdmissionResetDecisions()
{
    TaxiStandAdmissionDecision disabled = TaxiStandAdmissionPolicy.Evaluate(
        AdmissionObservation(enabled: false, deferrals: 8));
    Equal(TaxiStandAdmissionAction.Reset, disabled.Action);
    Equal(TaxiStandAdmissionDecisionReason.FeatureDisabled, disabled.Reason);

    TaxiStandAdmissionDecision invalidLimit = TaxiStandAdmissionPolicy.Evaluate(
        AdmissionObservation(limit: int.MaxValue));
    Equal(TaxiStandAdmissionAction.Reset, invalidLimit.Action);
    Equal(TaxiStandAdmissionDecisionReason.InvalidLimit, invalidLimit.Reason);

    TaxiStandAdmissionDecision negativeCount = TaxiStandAdmissionPolicy.Evaluate(
        AdmissionObservation(managed: -1));
    Equal(TaxiStandAdmissionAction.Reset, negativeCount.Action);
    Equal(TaxiStandAdmissionDecisionReason.InvalidObservation, negativeCount.Reason);

    TaxiStandAdmissionDecision badDeferrals = TaxiStandAdmissionPolicy.Evaluate(
        AdmissionObservation(deferrals: 9));
    Equal(TaxiStandAdmissionAction.Reset, badDeferrals.Action);
    Equal(TaxiStandAdmissionDecisionReason.InvalidObservation, badDeferrals.Reason);
}

static StandRouteOption StandRoute(
    ulong id,
    RouteProbeStatus status,
    uint token,
    long topology,
    long cost,
    int waiting = 0,
    bool active = true,
    bool allowsEnter = true)
{
    return new StandRouteOption(
        id,
        status,
        token,
        topology,
        cost,
        waiting,
        active,
        allowsEnter);
}

static CitizenStandState CitizenState(
    CitizenStandPhase phase,
    ulong target = 0,
    ulong lastFailed = 0,
    uint world = 1,
    long topology = 7,
    uint operationToken = 1,
    byte attempts = 0,
    long deadline = 0,
    long cooldownUntil = 0,
    bool ownsCommitted = false)
{
    return new CitizenStandState(
        phase,
        target,
        lastFailed,
        world,
        topology,
        operationToken,
        attempts,
        deadline,
        cooldownUntil,
        ownsCommitted);
}

static CitizenStandObservation CitizenObservation(long now)
{
    return new CitizenStandObservation(
        now,
        WorldEpoch: 1,
        TopologyVersion: 7,
        FeatureEnabled: true,
        InProtectedCatchment: true,
        HasCurbTaxiIntent: true,
        HasAssignedRideRequest: false,
        IsInVehicle: false,
        TargetReached: false,
        TargetStillValid: true,
        PathFailed: false,
        ProgressObserved: false,
        RouteProbeComplete: false,
        RouteProbeOperationToken: 0,
        LastApplyOperationToken: 0,
        LastApplyStatus: AssignmentApplyStatus.None);
}

static TaxiStandAdmissionObservation AdmissionObservation(
    bool enabled = true,
    int limit = 4,
    int managed = 4,
    bool opportunity = true,
    bool pristine = true,
    bool sameRequest = true,
    int deferrals = 0)
{
    return new TaxiStandAdmissionObservation(
        FeatureEnabled: enabled,
        MaximumManagedTaxis: limit,
        ManagedTaxiCount: managed,
        IsDispatcherOpportunity: opportunity,
        IsPristineReciprocalStandRequest: pristine,
        IsSameTrackedRequest: sameRequest,
        ConsecutiveDeferrals: deferrals);
}
