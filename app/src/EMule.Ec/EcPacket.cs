using System.Buffers.Binary;
using System.IO.Compression;

namespace EMule.Ec;

/// <summary>
/// An EC packet: an opcode plus a list of top-level tags.
/// On the wire it is preceded by an 8-byte header: uint32 flags, uint32 payload length (big-endian).
/// </summary>
public sealed class EcPacket
{
    public const uint FlagBase = 0x20;           // bit 5 always set, bit 6 always clear

    public byte OpCode { get; }
    public List<EcTag> Tags { get; } = new();

    public EcPacket(byte opCode) => OpCode = opCode;

    public EcPacket Add(EcTag tag)
    {
        Tags.Add(tag);
        return this;
    }

    public EcTag? Tag(ushort name) => Tags.FirstOrDefault(t => t.Name == name);

    public IEnumerable<EcTag> TagsNamed(ushort name) => Tags.Where(t => t.Name == name);

    /// <summary>Header + payload, ready to send. We never compress and never use UTF-8 numbers.</summary>
    public byte[] Serialize()
    {
        using var body = new MemoryStream();
        body.WriteByte(OpCode);
        EcTag.WriteChildren(body, Tags);
        var payload = body.ToArray();

        var buf = new byte[8 + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(buf, FlagBase);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(4), (uint)payload.Length);
        payload.CopyTo(buf, 8);
        return buf;
    }

    public static EcPacket Parse(uint flags, byte[] payload)
    {
        if ((flags & 0x60) != 0x20) throw new InvalidDataException($"bad EC flags 0x{flags:X}");
        if ((flags & ECFlags.EC_FLAG_UTF8_NUMBERS) != 0)
            throw new NotSupportedException("UTF-8 encoded numbers were not negotiated");

        if ((flags & ECFlags.EC_FLAG_ZLIB) != 0)
        {
            using var z = new ZLibStream(new MemoryStream(payload), CompressionMode.Decompress);
            using var outMs = new MemoryStream();
            z.CopyTo(outMs);
            payload = outMs.ToArray();
        }

        var r = new EcReader(payload, (flags & ECFlags.EC_FLAG_LARGE_TAG_COUNT) != 0);
        var packet = new EcPacket(r.UInt8());
        EcTag.ReadChildren(ref r, packet.Tags);
        return packet;
    }

    public override string ToString() => $"EC op 0x{OpCode:X2} ({Tags.Count} tags)";
}
