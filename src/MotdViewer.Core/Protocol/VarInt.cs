using System.Buffers.Binary;
using System.Text;

namespace MotdViewer.Core.Protocol;

/// <summary>
/// Minecraft protocol framing primitives: VarInt, VarLong, and length-prefixed strings.
/// </summary>
public static class VarInt
{
    public static void WriteVarInt(Stream stream, int value)
    {
        Span<byte> buffer = stackalloc byte[5];
        var written = WriteVarInt(buffer, value);
        stream.Write(buffer[..written]);
    }

    public static int WriteVarInt(Span<byte> buffer, int value)
    {
        var unsigned = (uint)value;
        var index = 0;
        do
        {
            var current = (byte)(unsigned & 0x7F);
            unsigned >>= 7;
            if (unsigned != 0)
            {
                current |= 0x80;
            }

            buffer[index++] = current;
        }
        while (unsigned != 0);

        return index;
    }

    public static byte[] GetVarIntBytes(int value)
    {
        var buffer = new byte[5];
        var length = WriteVarInt(buffer, value);
        return buffer[..length];
    }

    public static int ReadVarInt(Stream stream)
    {
        var result = 0;
        var position = 0;
        while (true)
        {
            var read = stream.ReadByte();
            if (read < 0)
            {
                throw new EndOfStreamException("Unexpected end of stream while reading a VarInt.");
            }

            result |= (read & 0x7F) << position;
            if ((read & 0x80) == 0)
            {
                return result;
            }

            position += 7;
            if (position >= 35)
            {
                throw new InvalidDataException("VarInt is too big.");
            }
        }
    }

    public static long ReadVarLong(Stream stream)
    {
        long result = 0;
        var position = 0;
        while (true)
        {
            var read = stream.ReadByte();
            if (read < 0)
            {
                throw new EndOfStreamException("Unexpected end of stream while reading a VarLong.");
            }

            result |= (long)(read & 0x7F) << position;
            if ((read & 0x80) == 0)
            {
                return result;
            }

            position += 7;
            if (position >= 70)
            {
                throw new InvalidDataException("VarLong is too big.");
            }
        }
    }

    public static void WriteVarLong(Stream stream, long value)
    {
        var unsigned = (ulong)value;
        do
        {
            var current = (byte)(unsigned & 0x7F);
            unsigned >>= 7;
            if (unsigned != 0)
            {
                current |= 0x80;
            }

            stream.WriteByte(current);
        }
        while (unsigned != 0);
    }

    public static void WriteString(Stream stream, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        WriteVarInt(stream, bytes.Length);
        stream.Write(bytes);
    }

    public static string ReadString(Stream stream)
    {
        var length = ReadVarInt(stream);
        if (length < 0 || length > 32 * 1024 * 1024)
        {
            throw new InvalidDataException($"Invalid string length {length}.");
        }

        var buffer = new byte[length];
        stream.ReadExactly(buffer);
        return Encoding.UTF8.GetString(buffer);
    }

    public static short ReadInt16(Stream stream)
    {
        Span<byte> buffer = stackalloc byte[2];
        stream.ReadExactly(buffer);
        return BinaryPrimitives.ReadInt16BigEndian(buffer);
    }

    public static long ReadInt64(Stream stream)
    {
        Span<byte> buffer = stackalloc byte[8];
        stream.ReadExactly(buffer);
        return BinaryPrimitives.ReadInt64BigEndian(buffer);
    }

    public static void WriteInt16(Stream stream, short value)
    {
        Span<byte> buffer = stackalloc byte[2];
        BinaryPrimitives.WriteInt16BigEndian(buffer, value);
        stream.Write(buffer);
    }
}
