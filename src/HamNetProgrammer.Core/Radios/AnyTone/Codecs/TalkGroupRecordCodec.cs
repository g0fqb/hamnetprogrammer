namespace HamNetProgrammer.Core.Radios.AnyTone.Codecs;

public sealed record TalkGroupRecord(string Name, uint DmrId, bool IsGroupCall = true);

/// <summary>
/// One talkgroup/contact record (100 bytes). Byte layout confirmed empirically against the real
/// device dump: CallType(1) + Name(34, ASCII, null-padded) + Id(4-byte BCD at offset 35)
/// + CallAlert(1) + reserved(60). The ID was first read as 3 bytes at offset 36, because the two
/// talkgroups used to check it (2348, 2350) are too short to show the difference. Dumps of the same
/// radio as programmed by RT Systems hold 7-digit ones, e.g. "TG2049881 XRF08" = 02 04 98 81.
/// </summary>
public static class TalkGroupRecordCodec
{
    public const int RecordLength = 100;
    private const int NameLength = 34;
    private const int IdOffset = 35;
    private const int IdLength = 4;

    public static byte[] Encode(TalkGroupRecord tg)
    {
        var bytes = new byte[RecordLength];
        bytes[0] = (byte)(tg.IsGroupCall ? 0x01 : 0x00);
        AsciiFieldCodec.Encode(tg.Name, NameLength).CopyTo(bytes, 1);
        BcdCodec.Encode(tg.DmrId, IdLength).CopyTo(bytes, IdOffset);
        return bytes;
    }

    public static TalkGroupRecord Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != RecordLength)
            throw new ArgumentException($"Talkgroup record must be {RecordLength} bytes.", nameof(bytes));

        var isGroupCall = bytes[0] == 0x01;
        var name = AsciiFieldCodec.Decode(bytes.Slice(1, NameLength));
        var dmrId = (uint)BcdCodec.Decode(bytes.Slice(IdOffset, IdLength));
        return new TalkGroupRecord(name, dmrId, isGroupCall);
    }
}
