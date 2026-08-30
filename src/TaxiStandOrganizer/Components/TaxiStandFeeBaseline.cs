using Colossal.Serialization.Entities;
using Unity.Entities;

namespace TaxiStandOrganizer.Components;

/// <summary>
/// Remembers the unmodified taxi-stand fee, including across save/load, so the
/// overload guard never compounds its own adjustment.
/// </summary>
public struct TaxiStandFeeBaseline : IComponentData, ISerializable
{
    private const byte CurrentVersion = 1;

    public ushort BaseFee;
    public ushort LastAppliedFee;

    public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
    {
        writer.Write(CurrentVersion);
        writer.Write(BaseFee);
        writer.Write(LastAppliedFee);
    }

    public void Deserialize<TReader>(TReader reader) where TReader : IReader
    {
        reader.Read(out byte _);
        reader.Read(out BaseFee);
        reader.Read(out LastAppliedFee);
    }
}

