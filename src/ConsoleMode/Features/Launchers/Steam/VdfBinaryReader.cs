using System.Text;

namespace ConsoleMode.Features.Launchers.Steam;

internal sealed class VdfBinaryReader
{
    private readonly byte[] _bytes;
    private int _position;

    public VdfBinaryReader(byte[] bytes)
    {
        _bytes = bytes;
    }

    public int Position
    {
        get => _position;
        set => _position = value;
    }

    public string ReadCString()
    {
        var builder = new StringBuilder();
        while (_position < _bytes.Length)
        {
            var value = _bytes[_position++];
            if (value == 0)
            {
                break;
            }

            builder.Append((char)value);
        }

        return builder.ToString();
    }

    public Dictionary<string, object?> ReadNode()
    {
        var node = new Dictionary<string, object?>(StringComparer.Ordinal);

        while (_position < _bytes.Length)
        {
            var type = _bytes[_position++];
            if (type == 0x08)
            {
                break;
            }

            var key = ReadCString();
            node[key] = type switch
            {
                0x00 => ReadNode(),
                0x01 => ReadCString(),
                0x02 => ReadInt32(),
                0x03 => ReadSingle(),
                0x07 => ReadUInt64(),
                0x0A => ReadInt64(),
                _ => null,
            };
        }

        return node;
    }

    private void Ensure(int count)
    {
        if (_position + count > _bytes.Length)
        {
            throw new EndOfStreamException("Unexpected end of VDF data.");
        }
    }

    private int ReadInt32()
    {
        Ensure(4);
        var value = BitConverter.ToInt32(_bytes, _position);
        _position += 4;
        return value;
    }

    private float ReadSingle()
    {
        Ensure(4);
        var value = BitConverter.ToSingle(_bytes, _position);
        _position += 4;
        return value;
    }

    private ulong ReadUInt64()
    {
        Ensure(8);
        var value = BitConverter.ToUInt64(_bytes, _position);
        _position += 8;
        return value;
    }

    private long ReadInt64()
    {
        Ensure(8);
        var value = BitConverter.ToInt64(_bytes, _position);
        _position += 8;
        return value;
    }
}
