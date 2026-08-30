using Colossal.Serialization.Entities;
using Unity.Entities;

namespace TaxiStandOrganizer.Components;

/// <summary>
/// Persists an ownership marker while the experimental supply gate has cleared
/// the stand-demand bit. Cleanup removes this marker but never sets demand to
/// true because an equal external false write cannot be distinguished safely.
/// </summary>
public struct TaxiStandDemandBaseline : IComponentData, ISerializable
{
    private const byte CurrentVersion = 1;

    public bool LastAppliedRequiresVehicles;

    public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
    {
        writer.Write(CurrentVersion);
        writer.Write(LastAppliedRequiresVehicles);
    }

    public void Deserialize<TReader>(TReader reader) where TReader : IReader
    {
        reader.Read(out byte _);
        reader.Read(out LastAppliedRequiresVehicles);
    }
}
