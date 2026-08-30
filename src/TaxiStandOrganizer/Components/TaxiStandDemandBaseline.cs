using Colossal.Serialization.Entities;
using TaxiStandOrganizer.Policy;
using Unity.Entities;

namespace TaxiStandOrganizer.Components;

/// <summary>
/// Persists an ownership marker while the experimental supply gate has cleared
/// the stand-demand bit. Cleanup removes this marker but never sets demand to
/// true because an equal external false write cannot be distinguished safely.
/// </summary>
public struct TaxiStandDemandBaseline : IComponentData, ISerializable
{
    public byte SerializedVersion;
    public bool LastAppliedRequiresVehicles;

    public static TaxiStandDemandBaseline Create()
    {
        return new TaxiStandDemandBaseline
        {
            SerializedVersion = PersistentStatePolicy.FrozenWireVersion,
            LastAppliedRequiresVehicles = false,
        };
    }

    public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
    {
        writer.Write(SerializedVersion);
        writer.Write(LastAppliedRequiresVehicles);
    }

    public void Deserialize<TReader>(TReader reader) where TReader : IReader
    {
        // This byte+bool payload is permanently frozen at v1.
        reader.Read(out byte serializedVersion);
        reader.Read(out bool lastAppliedRequiresVehicles);
        SerializedVersion = serializedVersion;
        LastAppliedRequiresVehicles = lastAppliedRequiresVehicles;
    }
}
