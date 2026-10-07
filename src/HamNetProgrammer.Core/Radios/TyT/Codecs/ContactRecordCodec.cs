namespace HamNetProgrammer.Core.Radios.TyT.Codecs;

/// <summary>
/// One MD-380/MD-390 contact record (36 bytes), per dmrconfig's contact_t (md380.c). Decode-only -
/// see ChannelRecordCodec's remarks on this session's read-only scope.
///
/// dmrconfig's own struct comment for the name field says "Bytes 4-19", which is wrong (a
/// uint16_t name[16] is 32 bytes, i.e. bytes 4-35) - a documentation typo in the upstream source,
/// not something to replicate. The real 36-byte record size is confirmed mechanically instead, by
/// the gap between OFFSET_CONTACTS and OFFSET_GLISTS (36000 = 1000 * 36) in TytMd380MemoryMap.
///
/// CallType's real-world values were verified against every valid contact in this user's own
/// dump (dumps/tyt_20260718_150353.bin - 26 contacts, all decoded and inspected, not sampled):
/// every talkgroup-style contact (e.g. "Worldwide callin", "UK Wide Calling" = the real Brandmeister
/// TG235) has type=1, matching dmrconfig's CALL_GROUP=1 - but every personal contact ("Richard",
/// "Nick", "Echo Test 9990") has type=10, NOT dmrconfig's documented CALL_PRIVATE=2. Real CPS
/// output disagrees with the upstream doc here, so CallType below models what was actually
/// observed (Group/Private/Unknown) rather than trusting the doc's constants blind - CALL_ALL has
/// no example in this dump to confirm either way, so any other raw value decodes as Unknown.
/// </summary>
public enum ContactCallType { Group, Private, Unknown }

public sealed record ContactRecord(
    uint DmrId,
    ContactCallType CallType,
    byte RawCallType,
    bool ReceiveTone,
    string Name);

public static class ContactRecordCodec
{
    public const int RecordLength = 36;

    public static ContactRecord Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != RecordLength)
            throw new ArgumentException($"MD-380 contact record must be {RecordLength} bytes.", nameof(bytes));

        var dmrId = (uint)(bytes[0] | (bytes[1] << 8) | (bytes[2] << 16));

        var byte3 = bytes[3];
        var rawType = (byte)(byte3 & 0b0001_1111);
        var receiveTone = ((byte3 >> 5) & 0b1) == 1;
        var callType = rawType switch
        {
            1 => ContactCallType.Group,
            10 => ContactCallType.Private,
            _ => ContactCallType.Unknown,
        };

        var name = DecodeName(bytes[4..36]);

        return new ContactRecord(dmrId, callType, rawType, receiveTone, name);
    }

    private static string DecodeName(ReadOnlySpan<byte> b)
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
