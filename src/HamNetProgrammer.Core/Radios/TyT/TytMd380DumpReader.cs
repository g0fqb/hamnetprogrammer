namespace HamNetProgrammer.Core.Radios.TyT;

/// <summary>
/// Reads a raw MD-380 memory dump produced by RunTytDump (HamNetProgrammer.Cli) - a single
/// contiguous capture of [TytMd380MemoryMap.DumpStartAddress, DumpStartAddress + data.Length),
/// with no manifest file. Unlike AnyTone/DumpReader (which stitches together many separately
/// captured, non-contiguous regions via a manifest CSV), the MD-380's whole codeplug lives in one
/// contiguous run, so record lookup is a straight address-to-file-offset subtraction.
/// </summary>
public sealed class TytMd380DumpReader
{
    private readonly byte[] _data;

    private TytMd380DumpReader(byte[] data) => _data = data;

    public static TytMd380DumpReader Load(string binaryPath) => new(File.ReadAllBytes(binaryPath));

    /// <summary>True if the dump fully covers the given absolute radio address range.</summary>
    public bool Covers(uint address, int length) =>
        address >= TytMd380MemoryMap.DumpStartAddress &&
        (long)(address - TytMd380MemoryMap.DumpStartAddress) + length <= _data.Length;

    public ReadOnlySpan<byte> GetRegion(uint address, int length)
    {
        if (!Covers(address, length))
            throw new ArgumentOutOfRangeException(nameof(address), $"Dump does not cover 0x{address:x6}..0x{address + length:x6} (only holds 0x{TytMd380MemoryMap.DumpStartAddress:x6}..0x{TytMd380MemoryMap.DumpStartAddress + _data.Length:x6}).");
        var offset = address - TytMd380MemoryMap.DumpStartAddress;
        return _data.AsSpan((int)offset, length);
    }

    public ReadOnlySpan<byte> GetChannelRecord(int index0Based)
    {
        if (index0Based < 0 || index0Based >= TytMd380MemoryMap.ChannelCount)
            throw new ArgumentOutOfRangeException(nameof(index0Based));
        var address = TytMd380MemoryMap.ChannelsAddress + (uint)index0Based * TytMd380MemoryMap.ChannelRecordLength;
        return GetRegion(address, TytMd380MemoryMap.ChannelRecordLength);
    }

    public ReadOnlySpan<byte> GetContactRecord(int index0Based)
    {
        if (index0Based < 0 || index0Based >= TytMd380MemoryMap.ContactCount)
            throw new ArgumentOutOfRangeException(nameof(index0Based));
        var address = TytMd380MemoryMap.ContactsAddress + (uint)index0Based * TytMd380MemoryMap.ContactRecordLength;
        return GetRegion(address, TytMd380MemoryMap.ContactRecordLength);
    }

    public ReadOnlySpan<byte> GetGroupListRecord(int index0Based)
    {
        if (index0Based < 0 || index0Based >= TytMd380MemoryMap.GroupListCount)
            throw new ArgumentOutOfRangeException(nameof(index0Based));
        var address = TytMd380MemoryMap.GroupListsAddress + (uint)index0Based * TytMd380MemoryMap.GroupListRecordLength;
        return GetRegion(address, TytMd380MemoryMap.GroupListRecordLength);
    }

    public ReadOnlySpan<byte> GetScanListRecord(int index0Based)
    {
        if (index0Based < 0 || index0Based >= TytMd380MemoryMap.ScanListCount)
            throw new ArgumentOutOfRangeException(nameof(index0Based));
        var address = TytMd380MemoryMap.ScanListsAddress + (uint)index0Based * TytMd380MemoryMap.ScanListRecordLength;
        return GetRegion(address, TytMd380MemoryMap.ScanListRecordLength);
    }

    public ReadOnlySpan<byte> GetZoneRecord(int index0Based)
    {
        if (index0Based < 0 || index0Based >= TytMd380MemoryMap.ZoneCount)
            throw new ArgumentOutOfRangeException(nameof(index0Based));
        var address = TytMd380MemoryMap.ZonesAddress + (uint)index0Based * TytMd380MemoryMap.ZoneRecordLength;
        return GetRegion(address, TytMd380MemoryMap.ZoneRecordLength);
    }
}
