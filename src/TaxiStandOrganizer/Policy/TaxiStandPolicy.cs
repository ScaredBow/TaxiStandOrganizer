using System;

namespace TaxiStandOrganizer.Policy;

/// <summary>
/// Game-independent policy decisions. Keeping these separate makes the safety
/// rules testable without a Cities: Skylines II installation.
/// </summary>
public static class TaxiStandPolicy
{
    public static bool IsWithinRadiusSquared(float distanceSquared, float radiusMeters)
    {
        return radiusMeters > 0f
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

    public static ushort ComputeCrowdingFee(
        ushort baseFee,
        int waitingPassengers,
        int softQueueLimit,
        int hardQueueLimit,
        int maximumMarkupPercent)
    {
        int waiting = Math.Max(0, waitingPassengers);
        int soft = Math.Max(0, softQueueLimit);
        int hard = Math.Max(soft + 1, hardQueueLimit);
        int markup = Math.Max(0, maximumMarkupPercent);

        if (baseFee == 0 || waiting <= soft || markup == 0)
        {
            return baseFee;
        }

        double pressure = (double)(waiting - soft) / (hard - soft);
        pressure = Math.Min(1d, Math.Max(0d, pressure));

        double multiplier = 1d + pressure * markup / 100d;
        uint result = (uint)Math.Round(baseFee * multiplier, MidpointRounding.AwayFromZero);
        result = Math.Min(result, ushort.MaxValue);

        if (result == baseFee && baseFee < ushort.MaxValue)
        {
            result++;
        }

        return (ushort)result;
    }
}
