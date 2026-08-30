using Colossal.Serialization.Entities;
using TaxiStandOrganizer.Policy;
using Unity.Entities;

namespace TaxiStandOrganizer.Components;

/// <summary>
/// Remembers the unmodified taxi-stand fee, including across save/load, so the
/// overload guard never compounds its own adjustment.
/// </summary>
public struct TaxiStandFeeBaseline : IComponentData, ISerializable
{
    public byte SerializedVersion;
    public ushort BaseFee;
    public ushort LastAppliedFee;

    public static TaxiStandFeeBaseline Create(ushort baseFee, ushort lastAppliedFee)
    {
        return new TaxiStandFeeBaseline
        {
            SerializedVersion = PersistentStatePolicy.FrozenWireVersion,
            BaseFee = baseFee,
            LastAppliedFee = lastAppliedFee,
        };
    }

    public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
    {
        writer.Write(SerializedVersion);
        writer.Write(BaseFee);
        writer.Write(LastAppliedFee);
    }

    public void Deserialize<TReader>(TReader reader) where TReader : IReader
    {
        // This byte+ushort+ushort payload is permanently frozen at v1.
        reader.Read(out byte serializedVersion);
        reader.Read(out ushort baseFee);
        reader.Read(out ushort lastAppliedFee);
        SerializedVersion = serializedVersion;
        BaseFee = baseFee;
        LastAppliedFee = lastAppliedFee;
    }
}
