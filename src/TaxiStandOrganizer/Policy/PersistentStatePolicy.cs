namespace TaxiStandOrganizer.Policy;

/// <summary>
/// Pure validation and cleanup policy for the fixed v1 serialized baseline
/// payloads. The existing component wire layouts are frozen: a future layout
/// must use a new component type rather than reinterpreting these payloads.
/// </summary>
public static class PersistentStatePolicy
{
    public const byte FrozenWireVersion = 1;

    public static bool IsSupportedVersion(byte serializedVersion)
    {
        return serializedVersion == FrozenWireVersion;
    }

    public static bool IsValidLaneBaseline(
        byte serializedVersion,
        ushort originalAvailability)
    {
        return IsSupportedVersion(serializedVersion)
            && originalAvailability > 0;
    }

    public static bool ShouldRestoreLaneAvailability(
        byte serializedVersion,
        ushort originalAvailability,
        ushort currentAvailability)
    {
        return IsValidLaneBaseline(serializedVersion, originalAvailability)
            && currentAvailability == 0;
    }

    public static bool IsValidFeeBaseline(
        byte serializedVersion,
        ushort baseFee,
        ushort lastAppliedFee)
    {
        return IsSupportedVersion(serializedVersion)
            && baseFee > 0
            && lastAppliedFee > baseFee;
    }

    public static bool ShouldRestoreStandFee(
        byte serializedVersion,
        ushort currentFee,
        ushort baseFee,
        ushort lastAppliedFee)
    {
        return IsValidFeeBaseline(serializedVersion, baseFee, lastAppliedFee)
            && currentFee == lastAppliedFee
            && currentFee != baseFee;
    }

    public static bool IsValidDemandMarker(
        byte serializedVersion,
        bool lastAppliedRequiresVehicles)
    {
        return IsSupportedVersion(serializedVersion)
            && !lastAppliedRequiresVehicles;
    }
}
