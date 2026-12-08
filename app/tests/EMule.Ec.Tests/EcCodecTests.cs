using System.Buffers.Binary;
using EMule.Ec;
using Xunit;

public class EcCodecTests
{
    private static EcPacket RoundTrip(EcPacket p)
    {
        var bytes = p.Serialize();
        var flags = BinaryPrimitives.ReadUInt32BigEndian(bytes);
        var len = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(4));
        Assert.Equal((uint)bytes.Length - 8, len);
        return EcPacket.Parse(flags, bytes[8..]);
    }

    [Fact]
    public void NestedTagsRoundTrip()
    {
        var p = new EcPacket(ECOpCodes.EC_OP_SEARCH_START)
            .Add(EcTag.Int(ECTagNames.EC_TAG_SEARCH_TYPE, 1)
                .Add(EcTag.String(ECTagNames.EC_TAG_SEARCH_NAME, "linux iso àè"))
                .Add(EcTag.Int(ECTagNames.EC_TAG_SEARCH_MIN_SIZE, 5_000_000_000))
                .Add(EcTag.Empty(ECTagNames.EC_TAG_SEARCH_FILE_TYPE).Add(EcTag.Int(0x123, 7))))
            .Add(EcTag.Hash(ECTagNames.EC_TAG_PARTFILE, Enumerable.Range(0, 16).Select(i => (byte)i).ToArray()));

        var q = RoundTrip(p);
        Assert.Equal(p.OpCode, q.OpCode);
        var s = q.Tag(ECTagNames.EC_TAG_SEARCH_TYPE)!;
        Assert.Equal(1UL, s.GetInt());
        Assert.Equal("linux iso àè", s.ChildString(ECTagNames.EC_TAG_SEARCH_NAME));
        Assert.Equal(5_000_000_000UL, s.ChildInt(ECTagNames.EC_TAG_SEARCH_MIN_SIZE));
        Assert.Equal(7UL, s.Child(ECTagNames.EC_TAG_SEARCH_FILE_TYPE)!.ChildInt(0x123));
        Assert.Equal("000102030405060708090a0b0c0d0e0f", q.Tag(ECTagNames.EC_TAG_PARTFILE)!.GetHashHex());
    }

    [Fact]
    public void WireFormatMatchesProtocolDocExample()
    {
        // EC_OP_STAT_REQ with EC_TAG_DETAIL_LEVEL (0x0004, sent as 0x0004<<1) = EC_DETAIL_CMD (uint8 0)
        var bytes = new EcPacket(ECOpCodes.EC_OP_STAT_REQ)
            .Add(EcTag.Int(ECTagNames.EC_TAG_DETAIL_LEVEL, 0)).Serialize();
        // flags 0x20, length 11, opcode 0x0A, count 1, name 0x0008, type uint8, len 1, value 0
        Assert.Equal(new byte[] { 0, 0, 0, 0x20, 0, 0, 0, 11, 0x0A, 0, 1, 0, 0x08, 2, 0, 0, 0, 1, 0 }, bytes);
    }

    [Fact]
    public void Md5MatchesKnownValue() =>
        Assert.Equal("5f4dcc3b5aa765d61d8327deb882cf99", EcConnection.Md5Hex("password"));
}
