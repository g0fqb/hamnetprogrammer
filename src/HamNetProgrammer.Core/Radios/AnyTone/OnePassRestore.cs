namespace HamNetProgrammer.Core.Radios.AnyTone;

/// <summary>
/// Undoes a write made with <see cref="AnyToneD878OnePassPlan"/>, the same way it was made: every flash
/// block that write entered is put back from the backup taken just before it, each block once, in order.
/// The write's log lists blocks rather than named regions, so the region-by-region restorer can't use it.
/// </summary>
public static class OnePassRestore
{
    private const uint BlockSize = AnyToneD878OnePassPlan.EraseBlockSize;
    private const int ChunkSize = 16;

    // Shared blocks hold settings between the named regions, so their whole used extent is kept.
    private static readonly (uint Address, int Length)[] SharedExtents =
    [
        (AnyToneD878CodeplugEncoder.RoamingBlockAddress, AnyToneD878CodeplugEncoder.RoamingBlockLength),
        (AnyToneD878CodeplugEncoder.GeneralUsedBitmapsBlockAddress, AnyToneD878CodeplugEncoder.GeneralUsedBitmapsBlockLength),
        (AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockAddress, AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockLength),
        .. AnyToneD878OnePassPlan.ExtraPreserved,
    ];

    /// <summary>One plan per programming session, normally just one. Throws InvalidOperationException,
    /// with nothing sent, if the backup can't be used safely.</summary>
    /// <param name="writtenAddresses">An address in each block the write sent.</param>
    /// <param name="read">Reads the radio as it is now, for the few bytes the backup doesn't hold.</param>
    public static IReadOnlyList<AnyToneD878OnePassPlan> Build(DumpReader backup, IEnumerable<uint> writtenAddresses, ReadRadioMemory read)
    {
        var regions = backup.RegionNames
            .Select(n => (Name: n, Address: backup.GetRegionAddress(n), backup.GetRegion(n).Length)).ToList();
        var blocks = writtenAddresses.Select(a => a / BlockSize * BlockSize).ToHashSet();

        // Channels point into the talkgroup list by position, so an old list has to come back with
        // the old channels even when a different write (or a sync) is what replaced it.
        foreach (var r in regions.Where(r => r.Name.StartsWith("TalkGroup") && backup.RegionSucceeded(r.Name) && !blocks.Contains(BlockOf(r.Address))))
        {
            var old = backup.GetRegion(r.Name);
            if (r.Name.StartsWith("TalkGroupList[") && old.IndexOfAnyExcept((byte)0x00, (byte)0xFF) < 0) continue;
            if (!old.SequenceEqual(read(r.Address, r.Length))) blocks.Add(BlockOf(r.Address));
        }

        // The radio routes calls with a lookup table that has to match the talkgroup list.
        var contactTable = new EncodedRegion("ContactIdTable", AnyToneD878CodeplugEncoder.ContactIdTableAddress, AnyToneD878CodeplugEncoder.BuildContactIdTable(backup));
        if (!contactTable.Data.AsSpan().SequenceEqual(read(contactTable.Address, contactTable.Data.Length))) blocks.Add(BlockOf(contactTable.Address));

        // Writing the used-bitmaps block wipes the settings block after it.
        if (blocks.Contains(AnyToneD878CodeplugEncoder.GeneralUsedBitmapsBlockAddress))
            blocks.Add(AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockAddress);

        var plans = new List<AnyToneD878OnePassPlan>();
        var session = new List<OnePassBlock>();
        foreach (var address in blocks.Order())
        {
            var block = address == BlockOf(contactTable.Address) ? AnyToneD878OnePassPlan.BuildBlock(address, [contactTable]) : BuildBlock(address, backup, regions.Where(r => r.Address < address + BlockSize && r.Address + r.Length > address).ToList(), read);
            // The settings block must stay in the same session as its neighbour.
            var keepTogether = address == AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockAddress
                && session.Count > 0 && session[^1].BlockAddress == AnyToneD878CodeplugEncoder.GeneralUsedBitmapsBlockAddress;
            var reserve = address == AnyToneD878CodeplugEncoder.GeneralUsedBitmapsBlockAddress ? AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockLength + 0x2B00 : 0;
            if (!keepTogether && session.Count > 0 && Bytes(session) + Bytes([block]) + reserve > AnyToneD878OnePassPlan.MaxSessionBytes)
            {
                plans.Add(AnyToneD878OnePassPlan.FromBlocks(session));
                session = [];
            }
            session.Add(block);
        }
        if (session.Count > 0) plans.Add(AnyToneD878OnePassPlan.FromBlocks(session));
        return plans;
    }

    // The radio's own identity (serial number and so on), which must not be copied from another radio.
    private const string OwnIdentityRegion = "LocalInformation";

    /// <summary>Plans putting a whole backup back, whatever has changed since: only the flash blocks that
    /// differ from the radio are sent. Empty if the radio already matches. Throws
    /// InvalidOperationException, with nothing sent, if the backup can't be used safely.</summary>
    public static IReadOnlyList<AnyToneD878OnePassPlan> BuildForWholeBackup(DumpReader backup, ReadRadioMemory read) =>
        Build(backup, FindDifferences(backup, read).SelectMany(d => d.Blocks), read);

    /// <summary>The documented parts of the radio that don't match the backup, and the flash blocks they
    /// differ in. Ignores the selected zone and channels, which the radio changes by itself.</summary>
    public static IReadOnlyList<(string Name, IReadOnlyList<uint> Blocks)> FindDifferences(DumpReader backup, ReadRadioMemory read)
    {
        var differences = new List<(string, IReadOnlyList<uint>)>();
        foreach (var name in backup.RegionNames.Where(n => !n.StartsWith("RawFill_") && n != OwnIdentityRegion && backup.RegionSucceeded(n)))
        {
            var address = backup.GetRegionAddress(name);
            var wanted = backup.GetRegion(name);
            var actual = read(address, wanted.Length);
            var blocks = new SortedSet<uint>();
            for (var i = 0; i < wanted.Length; i++)
                if (wanted[i] != actual[i] && !DumpComparer.IsChangedByTheRadio(address + (uint)i))
                    blocks.Add(BlockOf(address + (uint)i));
            if (blocks.Count > 0) differences.Add((name, blocks.ToList()));
        }
        return differences;
    }

    /// <summary>Answers reads from a backup that was just taken, and only asks the radio for what the
    /// backup doesn't hold.</summary>
    public static ReadRadioMemory ReadFrom(DumpReader justTaken, ReadRadioMemory radio)
    {
        var parts = justTaken.RegionNames.Where(justTaken.RegionSucceeded)
            .Select(n => (Name: n, Address: justTaken.GetRegionAddress(n), justTaken.GetRegion(n).Length)).ToList();
        return (address, length) =>
        {
            var result = new byte[length];
            var known = new bool[length];
            foreach (var part in parts.Where(p => p.Address < address + length && p.Address + p.Length > address))
            {
                var from = Math.Max(part.Address, address);
                var count = (int)(Math.Min(part.Address + (long)part.Length, address + (long)length) - from);
                justTaken.GetRegion(part.Name).Slice((int)(from - part.Address), count).CopyTo(result.AsSpan((int)(from - address)));
                known.AsSpan((int)(from - address), count).Fill(true);
            }
            return known.AsSpan().Contains(false) ? radio(address, length) : result;
        };
    }

    private static uint BlockOf(uint address) => address / BlockSize * BlockSize;
    private static int Bytes(IEnumerable<OnePassBlock> blocks) => blocks.Sum(b => b.Chunks.Count * ChunkSize);

    private static OnePassBlock BuildBlock(uint blockAddress, DumpReader backup, List<(string Name, uint Address, int Length)> regions, ReadRadioMemory read)
    {
        // RawFill is undocumented filler: used to fill in the extents below, never a reason to write.
        var named = regions.Where(r => !r.Name.StartsWith("RawFill_")).ToList();
        if (named.FirstOrDefault(r => !backup.RegionSucceeded(r.Name)) is { Name: not null } bad)
            throw new InvalidOperationException($"That backup is missing part of the radio's memory ({bad.Name}), so it can't be restored safely.");

        var data = new byte[BlockSize];
        var wanted = new bool[BlockSize];
        var known = new bool[BlockSize];
        void ForEachByte(uint address, int length, Action<int, int> action)
        {
            for (var i = 0; i < length; i++)
                if (address + (uint)i >= blockAddress && address + (uint)i < blockAddress + BlockSize)
                    action((int)(address + (uint)i - blockAddress), i);
        }

        foreach (var (address, length) in named.Select(r => (r.Address, r.Length)).Concat(SharedExtents))
            ForEachByte(address, length, (offset, _) => wanted[offset] = true);
        foreach (var r in regions.Where(r => backup.RegionSucceeded(r.Name)))
        {
            var bytes = backup.GetRegion(r.Name).ToArray();
            ForEachByte(r.Address, r.Length, (offset, i) => { data[offset] = bytes[i]; known[offset] = true; });
        }

        var parts = new List<EncodedRegion>();
        for (var start = 0; start < BlockSize; start += ChunkSize)
        {
            if (!wanted.AsSpan(start, ChunkSize).Contains(true)) continue;
            var end = start;
            while (end < BlockSize && wanted.AsSpan(end, ChunkSize).Contains(true)) end += ChunkSize;
            if (known.AsSpan(start, end - start).Contains(false))
            {
                var live = read(blockAddress + (uint)start, end - start);
                for (var i = start; i < end; i++) if (!known[i]) data[i] = live[i - start];
            }
            parts.Add(new EncodedRegion($"Backup of 0x{blockAddress + (uint)start:x8}", blockAddress + (uint)start, data[start..end]));
            start = end;
        }
        if (parts.Count == 0)
            throw new InvalidOperationException($"That backup has nothing for the radio's memory at 0x{blockAddress:x8}, so it can't be restored safely.");
        if (blockAddress == AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockAddress && data[AnyToneD878OnePassPlan.PasswordFlagOffset] == 0xFF)
            throw new InvalidOperationException("The settings area in that backup looks erased, so it can't be restored safely. Pick a different backup.");
        return AnyToneD878OnePassPlan.BuildBlock(blockAddress, parts);
    }
}
