namespace HamNetProgrammer.Core.Radios.TyT;

public sealed record MemoryRegion(string Name, uint Address, int Length);

/// <summary>
/// Known memory regions of the MD-380/MD-390 codeplug image, as reverse-engineered by the
/// dmrconfig project (OpenRTX/dmrconfig, md380.c - Apache 2.0, originally by Serge Vakulenko
/// KK6ABQ). Offsets and record sizes are that source's documented OFFSET_* constants and struct
/// sizes; the byte-level layout they describe (bitfield packing order, frequency BCD encoding,
/// name encoding) has additionally been independently verified byte-for-byte against a real dump
/// taken from this user's own MD-380 (dumps/tyt_20260718_150353.bin, 2026-07-18) - see
/// Codecs/ChannelRecordCodec's remarks for what exactly was cross-checked and how.
///
/// The MD-380 and MD-390 share this identical layout (qdmr/dmrconfig has no separate MD-380 class
/// at all). Other TyT-family radios (UV380/UV390/MD2017/DM-1701) use different offsets/sizes and
/// are NOT covered by this map - see dm1701_codeplug.hh's two-segment layout if that's ever added.
///
/// All addresses are absolute radio addresses (as used by TytDfuTransport.Read/RunTytDump), not
/// relative to any particular dump file's start.
/// </summary>
public static class TytMd380MemoryMap
{
    public const uint ImageSize = 0x40000;

    /// <summary>Everything below this is radio firmware/bootloader, not codeplug - matches the
    /// range RunTytDump already reads.</summary>
    public const uint DumpStartAddress = 0x002000;

    public const uint GeneralSettingsAddress = 0x02040;
    public const uint MessagesAddress = 0x02180;
    public const uint ContactsAddress = 0x05f80;
    public const uint GroupListsAddress = 0x0ec20;
    public const uint ZonesAddress = 0x149e0;
    public const uint ScanListsAddress = 0x18860;
    public const uint ChannelsAddress = 0x1ee00;

    public const int ContactRecordLength = 36;
    public const int GroupListRecordLength = 96;
    public const int ZoneRecordLength = 64;
    public const int ScanListRecordLength = 104;
    public const int ChannelRecordLength = 64;

    public const int ContactCount = 1000;
    public const int GroupListCount = 250;
    public const int ZoneCount = 250;
    public const int ScanListCount = 250;
    public const int ChannelCount = 1000;

    public static IReadOnlyList<MemoryRegion> GetBaselineRegions() =>
    [
        new("GeneralSettings", GeneralSettingsAddress, (int)(MessagesAddress - GeneralSettingsAddress)),
        new("Contacts", ContactsAddress, ContactCount * ContactRecordLength),
        new("GroupLists", GroupListsAddress, GroupListCount * GroupListRecordLength),
        new("Zones", ZonesAddress, ZoneCount * ZoneRecordLength),
        new("ScanLists", ScanListsAddress, ScanListCount * ScanListRecordLength),
        new("Channels", ChannelsAddress, ChannelCount * ChannelRecordLength),
    ];
}
