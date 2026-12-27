namespace HamNetProgrammer.Core.Radios.AnyTone.Codecs;

/// <summary>Revert Channel modes - byte values confirmed independently by both anytone-flash-tools
/// and qdmr's reverse-engineering docs.</summary>
public enum ScanListRevertMode : byte
{
    Selected = 0x00,
    SelectedTalkback = 0x01,
    PriorityChannel1 = 0x02,
    PriorityChannel2 = 0x03,
    LastCalled = 0x04,
    LastUsed = 0x05,
    PriorityChannel1Talkback = 0x06,
    PriorityChannel2Talkback = 0x07,
}

public sealed record ScanListRecord(
    string Name,
    IReadOnlyList<uint> MemberChannelIndices,
    uint? PriorityChannel1Index = null,
    uint? PriorityChannel2Index = null,
    double LookBackTimeA = ScanListRecord.DefaultLookBackTimeA,
    double LookBackTimeB = ScanListRecord.DefaultLookBackTimeB,
    double DropoutDelayTime = ScanListRecord.DefaultDropoutDelayTime,
    double DwellTime = ScanListRecord.DefaultDwellTime,
    ScanListRevertMode RevertMode = ScanListRevertMode.Selected)
{
    // As found on every list in a radio programmed with other software (July 2026).
    public const double DefaultLookBackTimeA = 2.0, DefaultLookBackTimeB = 3.0, DefaultDropoutDelayTime = 3.1, DefaultDwellTime = 3.1;
}

/// <summary>
/// One scan list record (144 bytes), as documented in anytone-flash-tools' at-d878uv_memory.md and
/// checked against the nine lists in a radio programmed with other software:
/// 0 unused, 1 priority select (0=off, 1=PC1, 2=PC2, 3=both), 2 and 4 priority channels, 6/8/10/12 the
/// four timings (seconds*10), 14 revert mode, 15 name (16 bytes), 31 unused, 32 up to 50 members.
/// Channels and timings are 2-byte little-endian, 0xFFFF = none.
///
/// Up to 0.4.5 this app wrote the timings as single bytes with nothing before the priority select, so
/// the name landed 5 bytes early and the members 6: the radio cut the first 5 letters off each name
/// and skipped the first 3 channels. Decode still reads those records correctly.
/// </summary>
public static class ScanListRecordCodec
{
    public const int RecordLength = 144;
    public const int MaxMembers = 50;
    private const int NameOffset = 15;
    private const int NameLength = 16;
    private const int MembersOffset = 32;
    private const ushort Unused = 0xFFFF;

    public static byte[] Encode(ScanListRecord sl)
    {
        if (sl.MemberChannelIndices.Count > MaxMembers)
            throw new ArgumentException($"A scan list can hold at most {MaxMembers} channels, got {sl.MemberChannelIndices.Count}.", nameof(sl));

        var bytes = new byte[RecordLength];

        byte prioritySelect = (sl.PriorityChannel1Index, sl.PriorityChannel2Index) switch
        {
            (not null, not null) => 3,
            (null, not null) => 2,
            (not null, null) => 1,
            (null, null) => 0,
        };
        bytes[1] = prioritySelect;
        WriteUInt16LE(bytes, 2, (ushort)(sl.PriorityChannel1Index ?? Unused));
        WriteUInt16LE(bytes, 4, (ushort)(sl.PriorityChannel2Index ?? Unused));
        WriteUInt16LE(bytes, 6, SecondsToRaw(sl.LookBackTimeA));
        WriteUInt16LE(bytes, 8, SecondsToRaw(sl.LookBackTimeB));
        WriteUInt16LE(bytes, 10, SecondsToRaw(sl.DropoutDelayTime));
        WriteUInt16LE(bytes, 12, SecondsToRaw(sl.DwellTime));
        bytes[14] = (byte)sl.RevertMode;

        AsciiFieldCodec.Encode(sl.Name, NameLength).CopyTo(bytes, NameOffset);

        for (var i = 0; i < MaxMembers; i++)
        {
            var value = i < sl.MemberChannelIndices.Count ? (ushort)sl.MemberChannelIndices[i] : Unused;
            WriteUInt16LE(bytes, MembersOffset + i * 2, value);
        }

        return bytes;
    }

    public static ScanListRecord Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != RecordLength)
            throw new ArgumentException($"Scan list record must be {RecordLength} bytes.", nameof(bytes));

        // The high byte of a timing that never exceeds 50, so always 0 - except in records written by
        // 0.4.5 or earlier, where it's the dropout delay (at least 1).
        if (bytes[7] != 0) return DecodeOldLayout(bytes);

        var name = AsciiFieldCodec.Decode(bytes.Slice(NameOffset, NameLength));
        var members = ReadMembers(bytes, MembersOffset);
        var priority1 = ReadUInt16LE(bytes, 2);
        var priority2 = ReadUInt16LE(bytes, 4);

        return new ScanListRecord(
            name,
            members,
            PriorityChannel1Index: priority1 == Unused ? null : priority1,
            PriorityChannel2Index: priority2 == Unused ? null : priority2,
            LookBackTimeA: RawToSeconds(ReadUInt16LE(bytes, 6)),
            LookBackTimeB: RawToSeconds(ReadUInt16LE(bytes, 8)),
            DropoutDelayTime: RawToSeconds(ReadUInt16LE(bytes, 10)),
            DwellTime: RawToSeconds(ReadUInt16LE(bytes, 12)),
            RevertMode: (ScanListRevertMode)bytes[14]);
    }

    private static List<uint> ReadMembers(ReadOnlySpan<byte> bytes, int offset)
    {
        var members = new List<uint>();
        for (var i = 0; i < MaxMembers; i++)
        {
            var value = ReadUInt16LE(bytes, offset + i * 2);
            if (value == Unused) break;
            members.Add(value);
        }
        return members;
    }

    private static ScanListRecord DecodeOldLayout(ReadOnlySpan<byte> bytes)
    {
        var priority1 = ReadUInt16LE(bytes, 1);
        var priority2 = ReadUInt16LE(bytes, 3);
        var record = new ScanListRecord(
            AsciiFieldCodec.Decode(bytes.Slice(10, NameLength)),
            ReadMembers(bytes, 26),
            PriorityChannel1Index: priority1 == Unused ? null : priority1,
            PriorityChannel2Index: priority2 == Unused ? null : priority2,
            RevertMode: (ScanListRevertMode)bytes[9]);
        // 0.5, 0.5, 0.1, 0.1 were that version's own defaults, not anyone's choice.
        return bytes[5] == 5 && bytes[6] == 5 && bytes[7] == 1 && bytes[8] == 1 ? record : record with
        {
            LookBackTimeA = RawToSeconds(bytes[5]), LookBackTimeB = RawToSeconds(bytes[6]),
            DropoutDelayTime = RawToSeconds(bytes[7]), DwellTime = RawToSeconds(bytes[8]),
        };
    }

    private static byte SecondsToRaw(double seconds)
    {
        var raw = (int)Math.Round(Math.Clamp(seconds, 0.1, 5.0) * 10);
        return (byte)Math.Clamp(raw, 1, 50);
    }

    private static double RawToSeconds(ushort raw) => raw / 10.0;

    private static void WriteUInt16LE(byte[] buffer, int offset, ushort value)
    {
        buffer[offset] = (byte)value;
        buffer[offset + 1] = (byte)(value >> 8);
    }

    private static ushort ReadUInt16LE(ReadOnlySpan<byte> buffer, int offset) =>
        (ushort)(buffer[offset] | (buffer[offset + 1] << 8));
}
