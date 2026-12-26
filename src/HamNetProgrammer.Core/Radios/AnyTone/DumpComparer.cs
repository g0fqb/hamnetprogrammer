namespace HamNetProgrammer.Core.Radios.AnyTone;

public sealed record DumpComparisonResult(int RegionsCompared, IReadOnlyList<string> MismatchedRegionNames, IReadOnlyList<string> SkippedRegionNames)
{
    public bool AllMatch => MismatchedRegionNames.Count == 0;
}

/// <summary>Compares two memory dumps region-by-region, matched by name - the general-purpose,
/// automated version of the "diff two full baselines" technique that found the ContactIdTable and
/// erase-block-disturb bugs by hand (see project history). Used to actually PROVE a radio matches
/// its pre-write baseline (e.g. after "nothing was recorded as written" or after a restore
/// completes) rather than just inferring it from the absence of a recorded write.
///
/// Regions present in one dump but not the other (an older baseline predating a memory-map
/// widening, most likely) are reported as skipped, not silently ignored or treated as mismatches -
/// there's nothing meaningful to compare them against. Regions whose read failed in either dump
/// (padded with zeros, not real data - see DumpReader.RegionSucceeded) are skipped the same way.</summary>
public static class DumpComparer
{
    // WorkModeZoneAIndex/BIndex (see AnyToneD878CodeplugEncoder's remarks) record which zone is
    // CURRENTLY selected on the radio's own front panel - real hardware confirmed, 2026-07-22: a
    // restore correctly reported "2 region(s) still differ" here after the radio's own live state
    // moved between the pre-write baseline and the post-restore verification dump, which looked
    // exactly like corruption (byte 0x1F of the ZoneChannelDefaults block, historically
    // password-flag-adjacent) until traced to this specific known-dynamic field. These two byte
    // addresses are the ONLY ones excluded - a genuine corruption anywhere else in the same region
    // (including the actual password flag, 7 bytes earlier) still gets caught normally.
    private static readonly HashSet<uint> KnownDynamicAddresses =
    [
        AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockAddress + AnyToneD878CodeplugEncoder.WorkModeZoneAIndexOffset,
        AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockAddress + AnyToneD878CodeplugEncoder.WorkModeZoneBIndexOffset,
    ];

    /// <summary>Whether the radio changes this byte by itself in normal use: the selected zone, and the
    /// channel last used in each zone. Turning the channel knob while a write was being checked looked
    /// like a fault and caused a needless repair (real radio, 2026-12-26). Everything around these bytes
    /// is still checked, so an erased or damaged block is still caught.</summary>
    internal static bool IsChangedByTheRadio(uint address)
    {
        const int bytesForAllZones = 250 * 2;
        const uint block = AnyToneD878CodeplugEncoder.ZoneChannelDefaultsBlockAddress;
        return KnownDynamicAddresses.Contains(address)
            || (address >= block + AnyToneD878CodeplugEncoder.ZoneAChannelOffset && address < block + AnyToneD878CodeplugEncoder.ZoneAChannelOffset + bytesForAllZones)
            || (address >= block + AnyToneD878CodeplugEncoder.ZoneBChannelOffset && address < block + AnyToneD878CodeplugEncoder.ZoneBChannelOffset + bytesForAllZones);
    }

    public static DumpComparisonResult Compare(DumpReader before, DumpReader after)
    {
        var mismatched = new List<string>();
        var skipped = new List<string>();
        var compared = 0;

        foreach (var name in before.RegionNames)
        {
            if (!after.HasRegion(name) || !before.RegionSucceeded(name) || !after.RegionSucceeded(name))
            {
                skipped.Add(name);
                continue;
            }

            var beforeData = before.GetRegion(name);
            var afterData = after.GetRegion(name);
            if (beforeData.Length != afterData.Length)
            {
                skipped.Add(name);
                continue;
            }

            // RawFill_* and anything overlapping the three shared blocks is undocumented flash a
            // restore deliberately never touches (see PlainRegionsForFullRestore's remarks) -
            // comparing it just reports expected, by-design differences as false failures. Added
            // 2026-07-23 after a real restore reported "24 mismatches" that were almost entirely
            // this category, leaving genuine problems (e.g. RadioIdList/contacts) buried in noise.
            var regionAddress = before.GetRegionAddress(name);
            if (name.StartsWith("RawFill_", StringComparison.Ordinal) || AnyToneD878CodeplugRestorer.OverlapsAnySharedBlock(regionAddress, beforeData.Length))
            {
                skipped.Add(name);
                continue;
            }

            compared++;

            var baseAddress = before.GetRegionAddress(name);
            for (var i = 0; i < beforeData.Length; i++)
            {
                if (beforeData[i] == afterData[i]) continue;
                if (KnownDynamicAddresses.Contains(baseAddress + (uint)i)) continue;
                mismatched.Add(name);
                break;
            }
        }

        return new DumpComparisonResult(compared, mismatched, skipped);
    }
}
