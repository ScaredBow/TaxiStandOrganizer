using System;

namespace TaxiStandOrganizer.Policy;

/// <summary>
/// Game-independent policy decisions. Keeping these separate makes the safety
/// rules testable without a Cities: Skylines II installation.
/// </summary>
public static class TaxiStandPolicy
{
    public const int MinimumPickupRadiusMeters = 25;
    public const int MaximumPickupRadiusMeters = 500;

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

    public static bool ShouldCancelPendingCurbRide(
        bool featureEnabled,
        bool hasAssignedRequest,
        bool laneIsSuppressed)
    {
        return featureEnabled
            && !hasAssignedRequest
            && laneIsSuppressed;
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
}
