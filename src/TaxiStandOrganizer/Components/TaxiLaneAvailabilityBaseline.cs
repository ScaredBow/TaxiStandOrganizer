using Colossal.Serialization.Entities;
using TaxiStandOrganizer.Policy;
using Unity.Entities;

namespace TaxiStandOrganizer.Components;

/// <summary>
/// Persists the lane's last vanilla taxi-availability value while the mod owns
/// its curb-boarding override. Keeping the baseline on the lane allows an
/// immediate, exact restore after save/load before vanilla's next Taxi pass.
/// </summary>
public struct TaxiLaneAvailabilityBaseline : IComponentData, ISerializable
{
    public byte SerializedVersion;
    public ushort OriginalAvailability;

    public static TaxiLaneAvailabilityBaseline Create(ushort originalAvailability)
    {
        return new TaxiLaneAvailabilityBaseline
        {
            SerializedVersion = PersistentStatePolicy.FrozenWireVersion,
            OriginalAvailability = originalAvailability,
        };
    }

    public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
    {
        writer.Write(SerializedVersion);
        writer.Write(OriginalAvailability);
    }

    public void Deserialize<TReader>(TReader reader) where TReader : IReader
    {
        // This byte+ushort payload is permanently frozen at v1. Unknown
        // versions consume the same fixed field count and remain quarantined
        // for a matching/newer mod instead of being laundered back to v1.
        reader.Read(out byte serializedVersion);
        reader.Read(out ushort originalAvailability);
        SerializedVersion = serializedVersion;
        OriginalAvailability = originalAvailability;
    }
}
