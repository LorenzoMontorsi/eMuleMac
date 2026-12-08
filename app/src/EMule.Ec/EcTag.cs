using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace EMule.Ec;

/// <summary>Data types of EC tags (ECTagTypes.h).</summary>
public enum EcTagType : byte
{
    Unknown = 0,
    Custom = 1,
    UInt8 = 2,
    UInt16 = 3,
    UInt32 = 4,
    UInt64 = 5,
    String = 6,
    Double = 7,
    IPv4 = 8,
    Hash16 = 9,
    UInt128 = 10,
}

/// <summary>
/// One node of an EC packet tree: a name, a typed value, and child tags.
/// Wire format (all numbers big-endian):
///   uint16 name&lt;&lt;1 | hasChildren, uint8 type, uint32 len,
///   [uint16 childCount, children...], data
/// where len = own data + every child's (7-byte header + len + 2 if it has children).
/// </summary>
public class EcTag
{
    public ushort Name { get; }
    public EcTagType Type { get; protected set; }
    public byte[] Data { get; protected set; }
    public List<EcTag> Children { get; } = new();

    public EcTag(ushort name, EcTagType type, byte[] data)
    {
        Name = name;
        Type = type;
        Data = data;
    }

    // ---- constructors for values -------------------------------------------------

    public static EcTag Empty(ushort name) => new(name, EcTagType.Custom, Array.Empty<byte>());

    /// <summary>Integer tag, using the smallest type that fits (the core reads any width).</summary>
    public static EcTag Int(ushort name, ulong value)
    {
        if (value <= byte.MaxValue) return new EcTag(name, EcTagType.UInt8, new[] { (byte)value });
        if (value <= ushort.MaxValue)
        {
            var b = new byte[2]; BinaryPrimitives.WriteUInt16BigEndian(b, (ushort)value);
            return new EcTag(name, EcTagType.UInt16, b);
        }
        if (value <= uint.MaxValue)
        {
            var b = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, (uint)value);
            return new EcTag(name, EcTagType.UInt32, b);
        }
        var l = new byte[8]; BinaryPrimitives.WriteUInt64BigEndian(l, value);
        return new EcTag(name, EcTagType.UInt64, l);
    }

    public static EcTag String(ushort name, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        var data = new byte[bytes.Length + 1]; // trailing NUL
        bytes.CopyTo(data, 0);
        return new EcTag(name, EcTagType.String, data);
    }

    public static EcTag Hash(ushort name, byte[] hash16)
    {
        if (hash16.Length != 16) throw new ArgumentException("hash must be 16 bytes");
        return new EcTag(name, EcTagType.Hash16, (byte[])hash16.Clone());
    }

    public EcTag Add(EcTag child)
    {
        Children.Add(child);
        return this;
    }

    // ---- reading values -----------------------------------------------------------

    public ulong GetInt() => Type switch
    {
        EcTagType.UInt8 when Data.Length >= 1 => Data[0],
        EcTagType.UInt16 when Data.Length >= 2 => BinaryPrimitives.ReadUInt16BigEndian(Data),
        EcTagType.UInt32 when Data.Length >= 4 => BinaryPrimitives.ReadUInt32BigEndian(Data),
        EcTagType.UInt64 when Data.Length >= 8 => BinaryPrimitives.ReadUInt64BigEndian(Data),
        _ => 0,
    };

    public string GetString()
    {
        var len = Data.Length;
        while (len > 0 && Data[len - 1] == 0) len--;
        return Encoding.UTF8.GetString(Data, 0, len);
    }

    public double GetDouble() =>
        double.TryParse(GetString(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;

    public byte[] GetHash() => Data.Length == 16 ? Data : new byte[16];

    public string GetHashHex() => Convert.ToHexString(GetHash()).ToLowerInvariant();

    /// <summary>IPv4 tags: 4 bytes address + 2 bytes port (network order).</summary>
    public IPEndPoint? GetIPv4()
    {
        if (Data.Length < 6) return null;
        var ip = new IPAddress(Data.AsSpan(0, 4));
        var port = BinaryPrimitives.ReadUInt16BigEndian(Data.AsSpan(4, 2));
        return new IPEndPoint(ip, port);
    }

    public EcTag? Child(ushort name) => Children.FirstOrDefault(c => c.Name == name);

    public IEnumerable<EcTag> ChildrenNamed(ushort name) => Children.Where(c => c.Name == name);

    public ulong ChildInt(ushort name, ulong fallback = 0) => Child(name)?.GetInt() ?? fallback;

    public string ChildString(ushort name, string fallback = "") => Child(name)?.GetString() ?? fallback;

    // ---- serialization ---------------------------------------------------------------

    /// <summary>Value of the TAGLEN field: own data plus every child's full encoded size.</summary>
    internal uint WireLength()
    {
        uint len = (uint)Data.Length;
        foreach (var c in Children)
        {
            len += 2 + 1 + 4 + c.WireLength();
            if (c.Children.Count > 0) len += 2;
        }
        return len;
    }

    internal void Write(Stream s)
    {
        Span<byte> hdr = stackalloc byte[7];
        BinaryPrimitives.WriteUInt16BigEndian(hdr, (ushort)((Name << 1) | (Children.Count > 0 ? 1 : 0)));
        hdr[2] = (byte)Type;
        BinaryPrimitives.WriteUInt32BigEndian(hdr[3..], WireLength());
        s.Write(hdr);
        if (Children.Count > 0) WriteChildren(s, Children);
        s.Write(Data);
    }

    internal static void WriteChildren(Stream s, List<EcTag> children)
    {
        Span<byte> cnt = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(cnt, (ushort)Math.Min(children.Count, 0xFFFE));
        s.Write(cnt);
        foreach (var c in children.Take(0xFFFE)) c.Write(s);
    }

    internal static EcTag Read(ref EcReader r)
    {
        var rawName = r.UInt16();
        var name = (ushort)(rawName >> 1);
        var hasChildren = (rawName & 1) != 0;
        var type = (EcTagType)r.UInt8();
        var len = r.UInt32();
        var tag = new EcTag(name, type, Array.Empty<byte>());
        if (hasChildren) ReadChildren(ref r, tag.Children);
        uint childrenLen = 0;
        foreach (var c in tag.Children)
        {
            childrenLen += 2 + 1 + 4 + c.WireLength();
            if (c.Children.Count > 0) childrenLen += 2;
        }
        if (len < childrenLen) throw new InvalidDataException("EC tag length smaller than its children");
        tag.Data = r.Bytes((int)(len - childrenLen));
        return tag;
    }

    internal static void ReadChildren(ref EcReader r, List<EcTag> into)
    {
        uint count = r.UInt16();
        if (count == 0xFFFF && r.LargeTagCount) count = r.UInt32();
        for (uint i = 0; i < count; i++) into.Add(Read(ref r));
    }

    public override string ToString() =>
        $"0x{Name:X4} {Type} [{Data.Length}b]" + (Children.Count > 0 ? $" +{Children.Count}" : "");
}

/// <summary>Big-endian reader over a packet payload.</summary>
internal ref struct EcReader
{
    private readonly ReadOnlySpan<byte> _buf;
    private int _pos;
    public bool LargeTagCount { get; }

    public EcReader(ReadOnlySpan<byte> buf, bool largeTagCount)
    {
        _buf = buf;
        _pos = 0;
        LargeTagCount = largeTagCount;
    }

    private ReadOnlySpan<byte> Take(int n)
    {
        if (n < 0 || _pos + n > _buf.Length) throw new InvalidDataException("truncated EC packet");
        var s = _buf.Slice(_pos, n);
        _pos += n;
        return s;
    }

    public byte UInt8() => Take(1)[0];
    public ushort UInt16() => BinaryPrimitives.ReadUInt16BigEndian(Take(2));
    public uint UInt32() => BinaryPrimitives.ReadUInt32BigEndian(Take(4));
    public byte[] Bytes(int n) => Take(n).ToArray();
}
