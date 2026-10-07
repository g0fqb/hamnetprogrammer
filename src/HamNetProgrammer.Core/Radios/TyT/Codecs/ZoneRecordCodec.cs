namespace HamNetProgrammer.Core.Radios.TyT.Codecs;

/// <summary>
/// One MD-380/MD-390 zone record (64 bytes), per dmrconfig's zone_t (md380.c). Decode-only - see
/// ChannelRecordCodec's remarks on this session's read-only scope.
///
/// Verified against this user's own dump: every zone (GB3IN, GB7DC, PMR 446, GB7IN two, Shark,
/// gb7sc) decodes to exactly the expected set of member channels - e.g. "PMR 446" contains
/// exactly the 8 PMR446 channels, in order (dumps/tyt_20260718_150353.bin).
/// </summary>
public sealed record ZoneRecord(string Name, IReadOnlyList<ushort> MemberChannelIndices);

public static class ZoneRecordCodec
{
    public const int RecordLength = 64;
    private const int MaxMembers = 16;

    public static ZoneRecord Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != RecordLength)
            throw new ArgumentException($"MD-380 zone record must be {RecordLength} bytes.", nameof(bytes));

        var name = DecodeName16(bytes[..32]);

        var members = new List<ushort>();
        for (var i = 0; i < MaxMembers; i++)
        {
            var offset = 32 + i * 2;
            var index = (ushort)(bytes[offset] | (bytes[offset + 1] << 8));
            if (index == 0 || index == 0xFFFF) continue; // both confirmed as "unused slot" in real data
            members.Add(index);
        }

        return new ZoneRecord(name, members);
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
