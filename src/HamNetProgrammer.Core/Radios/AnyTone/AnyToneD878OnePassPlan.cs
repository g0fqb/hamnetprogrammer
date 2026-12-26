namespace HamNetProgrammer.Core.Radios.AnyTone;

/// <summary>Reads <paramref name="length"/> bytes of radio memory starting at <paramref name="address"/>.</summary>
public delegate byte[] ReadRadioMemory(uint address, int length);

/// <summary>One 16-byte write command.</summary>
public readonly record struct OnePassChunk(uint Address, byte[] Data);

/// <summary>Everything the plan puts into one 256KB flash erase block. <paramref name="Image"/> runs
/// from the first planned byte to the last; anything in between that isn't planned is 0xFF (erased).</summary>
public sealed record OnePassBlock(uint BlockAddress, uint ImageAddress, byte[] Image, IReadOnlyList<OnePassChunk> Chunks);

public sealed record OnePassMismatch(uint BlockAddress, uint FirstAddress, int BytesDiffering);

/// <summary>
/// Plans a whole codeplug write as ONE programming session (one commit, one restart), following the
/// pattern decoded from a USB capture of RT Systems programming a real AT-D878UV II (2026-07-19):
/// 340,096 bytes in a single session, 28 erase blocks, in ascending order, each block visited exactly
/// once, sending only the used part of each block.
///
/// Why those rules matter: the radio erases a whole 256KB block when a write first enters it. Going
/// back to a block, or writing two neighbours in the wrong order (0x02500000 before 0x024C0000),
/// destroys data that was already sent. Every earlier single-session attempt in this project broke at
/// least one of the rules, so <see cref="Validate"/> refuses any plan that does, before anything is sent.
///
/// Because entering a block erases it, 16-byte chunks that are entirely 0xFF are not sent.
/// </summary>
public sealed class AnyToneD878OnePassPlan
{
    public const uint EraseBlockSize = 0x40000;
    private const int ChunkSize = 16;

    /// <summary>The size of the RT Systems write in the capture - the largest single session this
    /// project has direct evidence of the radio accepting.</summary>
    public const int MaxSessionBytes = 340_096;

    // Written by RT Systems inside blocks this project also rewrites, but outside the extents the
    // block-at-a-time writer preserves - so that writer erases them. Carried over here. They are not
    // checked afterwards, because the radio appears to update the first of them itself.
    internal static readonly (uint Address, int Length)[] ExtraPreserved =
    [
        (0x02501900, 0x02504400 - 0x02501900),
        (0x02582000, 0x20),
    ];

    internal const int PasswordFlagOffset = 7;

    public IReadOnlyList<OnePassBlock> Blocks { get; }
    public int TotalBytes => Blocks.Sum(b => b.Chunks.Count * ChunkSize);

    private AnyToneD878OnePassPlan(IReadOnlyList<OnePassBlock> blocks) => Blocks = blocks;

    /// <summary>Builds and validates the plan. <paramref name="read"/> is used to carry over live
    /// settings this project doesn't model. Throws InvalidOperationException, with nothing sent, if
    /// the plan would be unsafe.</summary>
    public static AnyToneD878OnePassPlan Build(IReadOnlyList<EncodedRegion> regions, ReadRadioMemory read)
    {
        if (!AnyToneD878CodeplugWriter.HasZoneChannelDefaults(regions) || !AnyToneD878CodeplugWriter.HasGeneralUsedBitmapsBlock(regions))
            throw new InvalidOperationException("There are no zones to write.");

        var sharedNames = AnyToneD878CodeplugEncoder.RoamingBlockRegionNames
            .Concat(AnyToneD878CodeplugEncoder.GeneralUsedBitmapsBlockRegionNames).ToHashSet();
        var parts = regions
            .Where(r => !sharedNames.Contains(r.Name) && !r.Name.StartsWith(AnyToneD878CodeplugEncoder.SharedBlockRegionPrefix))
            .Select(r => Trim(r, regions))
            .ToList();

        if (AnyToneD878CodeplugWriter.HasRoamingBlock(regions))
            parts.Add(AnyToneD878CodeplugWriter.BuildRoamingBlockRegion(read, regions));
        parts.Add(AnyToneD878CodeplugWriter.BuildGeneralUsedBitmapsBlockRegion(read, regions));

        var settings = AnyToneD878CodeplugWriter.BuildZoneChannelDefaultsRegion(read, regions);
        if (settings.Data[PasswordFlagOffset] == 0xFF)
            throw new InvalidOperationException("The radio's settings area looks erased, so it can't be carried over safely. Restore a known-good backup first.");
        parts.Add(settings);

        var touched = parts.Select(p => p.Address / EraseBlockSize).ToHashSet();
        foreach (var (address, length) in ExtraPreserved)
            if (touched.Contains(address / EraseBlockSize))
                parts.Add(new EncodedRegion("Preserved", address, read(address, length)));

        var blocks = new List<OnePassBlock>();
        foreach (var group in parts.Where(p => p.Data.Length > 0).GroupBy(p => p.Address / EraseBlockSize).OrderBy(g => g.Key))
            blocks.Add(BuildBlock(group.Key * EraseBlockSize, group.OrderBy(p => p.Address).ToList()));

        var plan = new AnyToneD878OnePassPlan(blocks);
        plan.Validate();
        return plan;
    }

    internal static AnyToneD878OnePassPlan FromBlocks(IReadOnlyList<OnePassBlock> blocks)
    {
        var plan = new AnyToneD878OnePassPlan(blocks);
        plan.Validate();
        return plan;
    }

    // The encoder pads these with zeros to their maximum size. The unused tail is marked unused in
    // the radio's own bitmaps, and RT Systems leaves it erased.
    private static EncodedRegion Trim(EncodedRegion region, IReadOnlyList<EncodedRegion> all)
    {
        if (region.Name == "Zones")
        {
            var used = all.First(r => r.Name == "ZonesUsed").Data.Sum(b => System.Numerics.BitOperations.PopCount(b));
            if (used == 0) throw new InvalidOperationException("There are no active zones for this radio.");
            return region with { Data = region.Data[..(used * 512)] };
        }

        if (region.Name.StartsWith("TalkGroupList["))
        {
            var last = Array.FindLastIndex(region.Data, b => b != 0);
            return region with { Data = region.Data[..((last / ChunkSize + 1) * ChunkSize)] };
        }

        return region;
    }

    internal static OnePassBlock BuildBlock(uint blockAddress, IReadOnlyList<EncodedRegion> parts)
    {
        var previousEnd = 0L;
        foreach (var p in parts)
        {
            if (p.Address < previousEnd)
                throw new InvalidOperationException($"'{p.Name}' at 0x{p.Address:x8} overlaps another part of the write.");
            previousEnd = (long)p.Address + p.Data.Length;
            if (previousEnd > (long)blockAddress + EraseBlockSize)
                throw new InvalidOperationException($"'{p.Name}' at 0x{p.Address:x8} crosses into the next flash block.");
            if (p.Address % ChunkSize != 0 || p.Data.Length % ChunkSize != 0)
                throw new InvalidOperationException($"'{p.Name}' at 0x{p.Address:x8} isn't aligned to 16 bytes.");
        }

        var start = parts[0].Address;
        var image = new byte[previousEnd - start];
        Array.Fill(image, (byte)0xFF);
        foreach (var p in parts) p.Data.CopyTo(image, (int)(p.Address - start));

        var chunks = new List<OnePassChunk>();
        for (var i = 0; i < image.Length; i += ChunkSize)
            if (image.AsSpan(i, ChunkSize).IndexOfAnyExcept((byte)0xFF) >= 0)
                chunks.Add(new OnePassChunk(start + (uint)i, image[i..(i + ChunkSize)]));
        if (chunks.Count == 0) // still has to be entered once, so that the radio erases it
            chunks.Add(new OnePassChunk(start, image[..ChunkSize]));

        return new OnePassBlock(blockAddress, start, image, chunks);
    }

    /// <summary>Checks the finished command list itself, independently of how it was built.</summary>
    public void Validate()
    {
        var seen = new HashSet<uint>();
        long previousAddress = -1;
        uint? current = null;
        foreach (var chunk in Blocks.SelectMany(b => b.Chunks))
        {
            if (chunk.Data.Length != ChunkSize || chunk.Address % ChunkSize != 0)
                throw new InvalidOperationException($"Bad write command at 0x{chunk.Address:x8}.");
            if (chunk.Address <= previousAddress)
                throw new InvalidOperationException($"Write at 0x{chunk.Address:x8} is out of order.");
            previousAddress = chunk.Address;

            var block = chunk.Address / EraseBlockSize;
            if (block == current) continue;
            if (!seen.Add(block))
                throw new InvalidOperationException($"Flash block 0x{block * EraseBlockSize:x8} would be written twice.");
            current = block;
        }

        var usedBitmaps = AnyToneD878CodeplugEncoder.GeneralUsedBitmapsBlockAddress / EraseBlockSize;
        var settings = AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockAddress / EraseBlockSize;
        if (seen.Contains(usedBitmaps) && !seen.Contains(settings))
            throw new InvalidOperationException("The settings block must always be rewritten after its neighbour.");

        if (TotalBytes > MaxSessionBytes)
            throw new InvalidOperationException($"This codeplug needs {TotalBytes:N0} bytes, more than the {MaxSessionBytes:N0} the radio is known to accept in one go. Use the normal write instead.");
    }

    public void Send(Action<uint, byte[]> write, Action<OnePassBlock, int, int>? onProgress = null)
    {
        Validate();
        var sent = 0;
        foreach (var block in Blocks)
        {
            foreach (var chunk in block.Chunks) write(chunk.Address, chunk.Data);
            sent += block.Chunks.Count * ChunkSize;
            onProgress?.Invoke(block, sent, TotalBytes);
        }
    }

    /// <summary>Reads back every planned block, including the parts expected to be erased, and returns
    /// the blocks that differ (none = good). Must run in a NEW session: reads inside the writing session
    /// return the old contents.</summary>
    public IReadOnlyList<OnePassMismatch> Verify(ReadRadioMemory read)
    {
        var mismatches = new List<OnePassMismatch>();
        foreach (var block in Blocks)
        {
            var actual = read(block.ImageAddress, block.Image.Length);
            uint first = 0;
            var count = 0;
            for (var i = 0; i < actual.Length; i++)
            {
                var address = block.ImageAddress + (uint)i;
                if (actual[i] == block.Image[i] || DumpComparer.IsChangedByTheRadio(address) || ExtraPreserved.Any(e => address >= e.Address && address < e.Address + e.Length)) continue;
                if (count++ == 0) first = address;
            }
            if (count > 0) mismatches.Add(new OnePassMismatch(block.BlockAddress, first, count));
        }
        return mismatches;
    }

    /// <summary>The blocks to rewrite one at a time after a failed check, in order. Rewriting the
    /// used-bitmaps block damages the settings block after it, so that one always follows.</summary>
    public IReadOnlyList<EncodedRegion> RepairRegions(IReadOnlyList<OnePassMismatch> mismatches)
    {
        var wanted = mismatches.Select(m => m.BlockAddress).ToHashSet();
        if (wanted.Contains(AnyToneD878CodeplugEncoder.GeneralUsedBitmapsBlockAddress))
            wanted.Add(AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockAddress);
        return Blocks.Where(b => wanted.Contains(b.BlockAddress))
            .Select(b => new EncodedRegion($"Block 0x{b.BlockAddress:x8}", b.ImageAddress, b.Image)).ToList();
    }

    /// <summary>Documented regions outside every planned block whose contents changed between two
    /// backups - nothing should touch these. RawFill_* (undocumented filler, known to vary by itself)
    /// is ignored.</summary>
    public IReadOnlyList<string> FindUnexpectedChanges(DumpReader before, DumpReader after)
    {
        var planned = Blocks.Select(b => b.BlockAddress).ToHashSet();
        return before.RegionNames
            .Where(n => !n.StartsWith("RawFill_") && after.HasRegion(n) && before.RegionSucceeded(n) && after.RegionSucceeded(n))
            .Where(n => !planned.Contains(before.GetRegionAddress(n) / EraseBlockSize * EraseBlockSize))
            .Where(n => !before.GetRegion(n).SequenceEqual(after.GetRegion(n)))
            .ToList();
    }
}
