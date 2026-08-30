namespace Unity.Entities
{
    public interface IComponentData
    {
    }
}

namespace Colossal.Serialization.Entities
{
    public interface IWriter
    {
        void Write(byte value);

        void Write(ushort value);

        void Write(bool value);
    }

    public interface IReader
    {
        void Read(out byte value);

        void Read(out ushort value);

        void Read(out bool value);
    }

    public interface ISerializable
    {
        void Serialize<TWriter>(TWriter writer) where TWriter : IWriter;

        void Deserialize<TReader>(TReader reader) where TReader : IReader;
    }
}

internal readonly record struct SerializedToken(Type Type, object Value);

internal sealed class TokenWriter : Colossal.Serialization.Entities.IWriter
{
    public List<SerializedToken> Tokens { get; } = new();

    public void Write(byte value)
    {
        Tokens.Add(new SerializedToken(typeof(byte), value));
    }

    public void Write(ushort value)
    {
        Tokens.Add(new SerializedToken(typeof(ushort), value));
    }

    public void Write(bool value)
    {
        Tokens.Add(new SerializedToken(typeof(bool), value));
    }
}

internal sealed class TokenReader : Colossal.Serialization.Entities.IReader
{
    private readonly IReadOnlyList<SerializedToken> _tokens;
    private int _index;

    public TokenReader(IReadOnlyList<SerializedToken> tokens)
    {
        _tokens = tokens;
    }

    public int Position => _index;

    public int Remaining => _tokens.Count - _index;

    public void Read(out byte value)
    {
        value = Read<byte>();
    }

    public void Read(out ushort value)
    {
        value = Read<ushort>();
    }

    public void Read(out bool value)
    {
        value = Read<bool>();
    }

    private T Read<T>()
    {
        if (_index >= _tokens.Count)
        {
            throw new InvalidDataException("Serialized token stream ended early.");
        }

        SerializedToken token = _tokens[_index++];
        if (token.Type != typeof(T))
        {
            throw new InvalidDataException(
                $"Expected {typeof(T).Name}; got {token.Type.Name}.");
        }

        return (T)token.Value;
    }
}
