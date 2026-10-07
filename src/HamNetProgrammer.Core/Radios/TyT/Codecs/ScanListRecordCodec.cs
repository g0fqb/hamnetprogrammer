namespace HamNetProgrammer.Core.Radios.TyT.Codecs;

/// <summary>
/// One MD-380/MD-390 scan list record (104 bytes), per dmrconfig's scanlist_t (md380.c).
/// Decode-only - see ChannelRecordCodec's remarks on this session's read-only scope.
///
/// Verified against this user's own dump: ScanList[0] ("GB3IN") decodes to exactly the 18
/// GB3IN/related channels that point at scanlist=1, every member index resolving to a real,
/// correctly-named channel; the two documented "constant" bytes (_unused1=0xf1, _unused2=0xff)
/// matched exactly (dumps/tyt_20260718_150353.bin).
///
/// PriorityChannel1/2Index and TxDesignatedChannelIndex are decoded as raw values only - real
/// data shows 0x0000 and 0x00ff where dmrconfig's own comment implies 0xffff means "none", so
/// this session doesn't have a confirmed "none" sentinel for these three fields (unlike channel
/// membership, where 0/0xffff-as-empty was cross-checked against many real scan lists including a
/// genuinely all-empty one). Not blocking for a read+review workflow - deferred.
/// </summary>
public sealed record ScanListRecord(
    string Name,
    ushort PriorityChannel1Index,
    ushort PriorityChannel2Index,
    ushort TxDesignatedChannelIndex,
    IReadOnlyList<ushort> MemberChannelIndices);

public static class ScanListRecordCodec
{
    public const int RecordLength = 104;
    private const int MaxMembers = 31;

    public static ScanListRecord Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != RecordLength)
            throw new ArgumentException($"MD-380 scan list record must be {RecordLength} bytes.", nameof(bytes));

        var name = DecodeName16(bytes[..32]);
        var p1 = (ushort)(bytes[32] | (bytes[33] << 8));
        var p2 = (ushort)(bytes[34] | (bytes[35] << 8));
        var txd = (ushort)(bytes[36] | (bytes[37] << 8));

        var members = new List<ushort>();
        for (var i = 0; i < MaxMembers; i++)
        {
            var offset = 42 + i * 2;
            var index = (ushort)(bytes[offset] | (bytes[offset + 1] << 8));
            if (index == 0 || index == 0xFFFF) continue; // both confirmed as "unused slot" in real data
            members.Add(index);
        }

        return new ScanListRecord(name, p1, p2, txd, members);
    }

    private static string DecodeName16(ReadOnlySpan<byte> b)
    {
        var chars = new char[16];
        var length = 0;
        for (var i = 0; i < 16; i++)
        {
            var code = (ushort)(b[i * 2] | (b[i * 2 + 1] << 8));
            if (code == 0) break;
            chars[length++] = (char)code;
        }
        return new string(chars, 0, length);
    }
}
