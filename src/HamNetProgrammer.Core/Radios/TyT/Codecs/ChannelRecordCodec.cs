namespace HamNetProgrammer.Core.Radios.TyT.Codecs;

/// <summary>
/// One MD-380/MD-390 channel record (64 bytes), per dmrconfig's channel_t (md380.c). Decode-only:
/// this session's scope is deliberately read-only (import an existing codeplug into the library),
/// not write - see project notes on why a write path for this radio needs its own, separately
/// scoped and tested effort before ever being pointed at real hardware.
///
/// Byte layout independently verified field-by-field against a real dump from this user's own
/// MD-380 (dumps/tyt_20260718_150353.bin, 2026-07-18, channel 0 = "GB3IN WW"): every documented
/// "constant" reserved-bit pattern in the struct (byte 3's 0b10, byte 4's 0b01, byte 13/14/15's
/// 0/0/0xff, bytes 30-31's 0xff 0xff) matched exactly, the decoded name matched exactly, and the
/// decoded RX/TX frequency pair (439.650000/430.650000 MHz) is a correct standard UK 70cm -9MHz
/// repeater duplex split - independently confirmed twice, on two different real channels.
///
/// C bitfields are packed LSB-first for the first-declared member (confirmed by the above, not
/// assumed) - e.g. byte 0's first field, channel_mode, occupies bits 0-1, not 6-7.
///
/// Deliberately unmodeled for this first pass (present in the struct but not decoded below, since
/// none of it was needed to prove the layout or is likely to matter for a read+review workflow):
/// talkaround, rx_only, autoscan, squelch, lone_worker, privacy/privacy_no/*_call_conf, vox,
/// tot/tot_rekey_delay, emergency_system_index, rx/tx_signaling_syst, rx/tx_ref_frequency,
/// in_call_criteria, uncompressed_udp, display_pttid_dis. DCS tones (as opposed to CTCSS) are also
/// deliberately unmodeled - the tag-bit scheme is documented (see encode_tone in dmrconfig's
/// util.c) but this fixture has no DCS-tagged channel to verify a decode against, unlike CTCSS's
/// simple all-disabled (0xffff) case which IS represented below.
/// </summary>
public sealed record ChannelRecord(
    long RxFrequencyHz,
    long TxFrequencyHz,
    bool IsDigital,
    byte Bandwidth, // 0=12.5kHz, 1=20kHz, 2=25kHz (BW_12_5_KHZ/BW_20_KHZ/BW_25_KHZ)
    byte ColorCode, // 0-15
    byte RepeaterSlot, // 1 or 2 - stored directly, not 0-based (unlike scan/group list index below)
    ushort ContactNameIndex, // 1-based index into Contacts; 0 = none (by symmetry with scan/group list - not independently confirmed, this fixture's channels are all non-zero)
    byte ScanListIndex, // 1-based index into ScanLists; 0 = none
    byte GroupListIndex, // 1-based index into GroupLists; 0 = none
    bool HighPower,
    byte AdmitCriteria, // 0=Always, 1=ChannelFree, 2=CorrectTone, 3=CorrectColorCode (ADMIT_*)
    string Name,
    double? CtcssEncodeHz = null,
    double? CtcssDecodeHz = null);

public static class ChannelRecordCodec
{
    public const int RecordLength = 64;

    public static ChannelRecord Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != RecordLength)
            throw new ArgumentException($"MD-380 channel record must be {RecordLength} bytes.", nameof(bytes));

        var byte0 = bytes[0];
        var isDigital = (byte0 & 0b11) == 2; // MODE_DIGITAL=2, MODE_ANALOG=1
        var bandwidth = (byte)((byte0 >> 2) & 0b11);

        var byte1 = bytes[1];
        var repeaterSlot = (byte)((byte1 >> 2) & 0b11);
        var colorCode = (byte)((byte1 >> 4) & 0b1111);

        var byte4 = bytes[4];
        var highPower = ((byte4 >> 5) & 0b1) == 1; // POWER_HIGH=1
        var admitCriteria = (byte)((byte4 >> 6) & 0b11);

        var contactNameIndex = (ushort)(bytes[6] | (bytes[7] << 8));
        var scanListIndex = bytes[11];
        var groupListIndex = bytes[12];

        var rxFrequencyHz = DecodeFrequency(bytes[16..20]);
        var txFrequencyHz = DecodeFrequency(bytes[20..24]);

        var ctcssRx = (ushort)(bytes[24] | (bytes[25] << 8));
        var ctcssTx = (ushort)(bytes[26] | (bytes[27] << 8));
        var ctcssDecodeHz = DecodeCtcssOnly(ctcssRx);
        var ctcssEncodeHz = DecodeCtcssOnly(ctcssTx);

        var name = DecodeName(bytes[32..64]);

        return new ChannelRecord(
            rxFrequencyHz, txFrequencyHz, isDigital, bandwidth, colorCode, repeaterSlot,
            contactNameIndex, scanListIndex, groupListIndex, highPower, admitCriteria, name,
            ctcssEncodeHz, ctcssDecodeHz);
    }

    /// <summary>Decodes dmrconfig's packed abcdefgh BCD frequency format (10Hz resolution) from
    /// its 4-byte little-endian on-disk representation - see mhz_to_abcdefgh/print_freq in
    /// dmrconfig's util.c. Digit 'a' (the 100MHz digit) ends up in the HIGH nibble of the LAST
    /// byte, not the first - the opposite byte order from AnyTone's BcdCodec, because this value
    /// is a native uint32_t on a little-endian CPU rather than a natural big-endian digit stream.
    /// Confirmed against real data - see this file's remarks.</summary>
    private static long DecodeFrequency(ReadOnlySpan<byte> b)
    {
        var a = (b[3] >> 4) & 0xF;
        var bb = b[3] & 0xF;
        var c = (b[2] >> 4) & 0xF;
        var d = b[2] & 0xF;
        var e = (b[1] >> 4) & 0xF;
        var f = b[1] & 0xF;
        var g = (b[0] >> 4) & 0xF;
        var h = b[0] & 0xF;
        var tenHzUnits = ((((((a * 10 + bb) * 10 + c) * 10 + d) * 10 + e) * 10 + f) * 10 + g) * 10 + h;
        return (long)tenHzUnits * 10;
    }

    /// <summary>Decodes only the "disabled" and CTCSS cases of the tone field - see this file's
    /// remarks for why DCS is deliberately left unhandled (returns null, same as disabled).</summary>
    private static double? DecodeCtcssOnly(ushort raw)
    {
        if (raw == 0xFFFF) return null;
        var tag = (raw >> 14) & 0b11;
        if (tag != 0) return null; // DCS normal (2) or inverted (3) - not decoded here
        var a = (raw >> 12) & 0xF;
        var b = (raw >> 8) & 0xF;
        var c = (raw >> 4) & 0xF;
        var d = raw & 0xF;
        var tenthsHz = ((a * 10 + b) * 10 + c) * 10 + d;
        return tenthsHz / 10.0;
    }

    /// <summary>16 UTF-16LE code units, zero-terminated/zero-padded - see utf8_decode in
    /// dmrconfig's util.c (writes a UCS-2 string then zero-fills the remainder).</summary>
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
