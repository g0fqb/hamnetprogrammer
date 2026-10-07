namespace HamNetProgrammer.Core.Radios.TyT.Codecs;

/// <summary>
/// One MD-380/MD-390 group (RX group) list record (96 bytes), per dmrconfig's grouplist_t
/// (md380.c). Decode-only - see ChannelRecordCodec's remarks on this session's read-only scope.
///
/// Verified against this user's own dump: GroupList[0] ("GB7IN") decodes to exactly the set of
/// talkgroup contacts referenced by the GB3IN repeater channels that point at grouplist=1, with
/// every member index resolving to a real, correctly-named contact (dumps/tyt_20260718_150353.bin).
/// </summary>
public sealed record GroupListRecord(string Name, IReadOnlyList<ushort> MemberContactIndices);

public static class GroupListRecordCodec
{
    public const int RecordLength = 96;
    private const int MaxMembers = 32;

    public static GroupListRecord Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != RecordLength)
            throw new ArgumentException($"MD-380 group list record must be {RecordLength} bytes.", nameof(bytes));

        var name = DecodeName16(bytes[..32]);

        var members = new List<ushort>();
        for (var i = 0; i < MaxMembers; i++)
        {
            var offset = 32 + i * 2;
            var index = (ushort)(bytes[offset] | (bytes[offset + 1] << 8));
            if (index == 0) continue; // 0 = unused slot, per confirmed data (not necessarily a hard list terminator)
            members.Add(index);
        }

        return new GroupListRecord(name, members);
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
