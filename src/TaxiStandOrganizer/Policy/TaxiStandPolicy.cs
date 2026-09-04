using System;

namespace TaxiStandOrganizer.Policy;

public readonly record struct TaxiStandNumericSettings(
    int PickupRadiusMeters,
    int MaximumManagedTaxisPerStand,
    int SoftQueueLimit,
    int HardQueueLimit,
    int MaximumCrowdingMarkupPercent);

public readonly record struct CatchmentReconcileObservation(
    bool Initialized,
    bool SettingsChanged,
    bool StandTopologyChanged,
    bool LaneStructureChanged,
    bool LaneGeometryChanged,
    bool TaxiAvailabilityPassApplied,
    bool PeriodicSafetyAuditDue);

/// <summary>
/// Game-independent policy decisions. Keeping these separate makes the safety
/// rules testable without a Cities: Skylines II installation.
/// </summary>
public static class TaxiStandPolicy
{
    public const int MinimumPickupRadiusMeters = 25;
    public const int MaximumPickupRadiusMeters = 500;
    public const int MinimumSoftQueueLimit = 1;
    public const int MaximumSoftQueueLimit = 100;
    public const int MinimumHardQueueLimit = 2;
    public const int MaximumHardQueueLimit = 200;
    public const int MinimumCrowdingMarkupPercent = 0;
    public const int MaximumCrowdingMarkupPercent = 400;

    /// <summary>
    /// Normalizes values read from a settings asset to the same bounds exposed
    /// by the options UI. The full-pressure threshold is additionally kept
    /// strictly above the soft threshold.
    /// </summary>
    public static TaxiStandNumericSettings NormalizeNumericSettings(
        int pickupRadiusMeters,
        int maximumManagedTaxisPerStand,
        int softQueueLimit,
        int hardQueueLimit,
        int maximumCrowdingMarkupPercent)
    {
        int soft = Clamp(
            softQueueLimit,
            MinimumSoftQueueLimit,
            MaximumSoftQueueLimit);
        int hard = Clamp(
            hardQueueLimit,
            MinimumHardQueueLimit,
            MaximumHardQueueLimit);
        hard = Math.Max(hard, soft + 1);

        return new TaxiStandNumericSettings(
            PickupRadiusMeters: Clamp(
                pickupRadiusMeters,
                MinimumPickupRadiusMeters,
                MaximumPickupRadiusMeters),
            MaximumManagedTaxisPerStand: Clamp(
                maximumManagedTaxisPerStand,
                TaxiStandAdmissionPolicy.MinimumManagedTaxiLimit,
                TaxiStandAdmissionPolicy.MaximumManagedTaxiLimit),
            SoftQueueLimit: soft,
            HardQueueLimit: hard,
            MaximumCrowdingMarkupPercent: Clamp(
                maximumCrowdingMarkupPercent,
                MinimumCrowdingMarkupPercent,
                MaximumCrowdingMarkupPercent));
    }

    public static bool IsSupportedPickupRadius(int radiusMeters)
    {
        return radiusMeters >= MinimumPickupRadiusMeters
            && radiusMeters <= MaximumPickupRadiusMeters;
    }

    public static bool IsWithinRadiusSquared(float distanceSquared, float radiusMeters)
    {
        return radiusMeters >= MinimumPickupRadiusMeters
            && radiusMeters <= MaximumPickupRadiusMeters
            && distanceSquared >= 0f
            && distanceSquared <= radiusMeters * radiusMeters;
    }

    /// <summary>
    /// Packs two signed grid coordinates into non-overlapping 32-bit fields.
    /// </summary>
    public static long PackGridCell(int x, int z)
    {
        return ((long)x << 32) | (uint)z;
    }

    /// <summary>
    /// Adds one exact floating-point position bit pattern to an
    /// order-independent 64-bit topology signature.
    /// </summary>
    public static ulong AccumulateStandPositionSignature(
        ulong aggregate,
        uint xBits,
        uint yBits,
        uint zBits)
    {
        unchecked
        {
            const ulong fnvOffset = 14695981039346656037UL;
            const ulong fnvPrime = 1099511628211UL;
            ulong positionHash = fnvOffset;
            positionHash = (positionHash ^ xBits) * fnvPrime;
            positionHash = (positionHash ^ yBits) * fnvPrime;
            positionHash = (positionHash ^ zBits) * fnvPrime;
            return aggregate + Mix64(positionHash);
        }
    }

    /// <summary>
    /// Finalizes an order-independent stand-position signature while retaining
    /// multiplicity through the position count.
    /// </summary>
    public static ulong FinalizeStandPositionSignature(ulong aggregate, int positionCount)
    {
        if (positionCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(positionCount));
        }

        unchecked
        {
            return Mix64(aggregate ^ ((ulong)(uint)positionCount * 0x9E3779B97F4A7C15UL));
        }
    }

    public static bool ShouldCancelPendingCurbRide(
        bool featureEnabled,
        bool hasAssignedRequest,
        bool hasActiveTransportState,
        bool laneIsSuppressed,
        bool pathCanReplan)
    {
        return featureEnabled
            && !hasAssignedRequest
            && !hasActiveTransportState
            && laneIsSuppressed
            && pathCanReplan;
    }

    /// <summary>
    /// Decides whether the parking-lane catchment must be rebuilt. Geometry
    /// and structure signals are authoritative; the periodic audit remains a
    /// drift-repair safety net rather than the only detector for road edits.
    /// </summary>
    public static bool ShouldReconcileCatchments(
        in CatchmentReconcileObservation observation)
    {
        return !observation.Initialized
            || observation.SettingsChanged
            || observation.StandTopologyChanged
            || observation.LaneStructureChanged
            || observation.LaneGeometryChanged
            || observation.TaxiAvailabilityPassApplied
            || observation.PeriodicSafetyAuditDue;
    }

    public static bool ShouldRestoreCrowdingFee(
        ushort currentFee,
        ushort baseFee,
        ushort lastAppliedFee)
    {
        return currentFee == lastAppliedFee
            && currentFee != baseFee;
    }

    public static ushort ComputeCrowdingFee(
        ushort baseFee,
        int waitingPassengers,
        int softQueueLimit,
        int hardQueueLimit,
        int maximumMarkupPercent)
    {
        // Settings are normally constrained by the UI, but a hand-edited or
        // version-skewed settings asset can still contain any Int32 value.
        // Normalize in 64-bit space so soft + 1 and later differences cannot
        // wrap before the policy reaches its final ushort clamp.
        long waiting = Math.Max(0L, waitingPassengers);
        long soft = Math.Max(0L, softQueueLimit);
        long hard = Math.Max(soft + 1L, (long)hardQueueLimit);
        long markup = Math.Max(0L, maximumMarkupPercent);

        if (baseFee == 0 || waiting <= soft || markup == 0)
        {
            return baseFee;
        }

        double pressure = (double)(waiting - soft) / (hard - soft);
        pressure = Math.Min(1d, Math.Max(0d, pressure));

        double multiplier = 1d + pressure * markup / 100d;
        double unboundedResult = Math.Round(
            baseFee * multiplier,
            MidpointRounding.AwayFromZero);
        uint result = unboundedResult >= ushort.MaxValue
            ? ushort.MaxValue
            : (uint)unboundedResult;

        if (result == baseFee && baseFee < ushort.MaxValue)
        {
            result++;
        }

        return (ushort)result;
    }

    private static ulong Mix64(ulong value)
    {
        unchecked
        {
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
            return value ^ (value >> 31);
        }
    }

    private static int Clamp(int value, int minimum, int maximum)
    {
        return Math.Min(maximum, Math.Max(minimum, value));
    }
}
