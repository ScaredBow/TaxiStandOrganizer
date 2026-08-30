using Colossal.Serialization.Entities;
using Unity.Entities;

namespace TaxiStandOrganizer.Components;

/// <summary>
/// Persists the lane's last vanilla taxi-availability value while the mod owns
/// its curb-boarding override. Keeping the baseline on the lane allows an
/// immediate, exact restore after save/load before vanilla's next Taxi pass.
/// </summary>
public struct TaxiLaneAvailabilityBaseline : IComponentData, ISerializable
{
    private const byte CurrentVersion = 1;

    public ushort OriginalAvailability;

    public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
    {
        writer.Write(CurrentVersion);
        writer.Write(OriginalAvailability);
    }

    public void Deserialize<TReader>(TReader reader) where TReader : IReader
    {
        reader.Read(out byte _);
        reader.Read(out OriginalAvailability);
    }
}
