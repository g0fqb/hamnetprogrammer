using HamNetProgrammer.Core.Radios.AnyTone.CallsignDb;

namespace HamNetProgrammer.Core.Radios.AnyTone;

/// <summary>Which people go into the radio's callsign list. Nearly all of a sync's time is spent
/// sending this list at about 35KB a second, so a shorter list is the only thing that makes it quick.</summary>
public enum CallsignArea { Worldwide, Europe, UkAndIreland }

/// <summary>
/// Plans "Sync Reference Data" (talkgroup list + callsign list) as one programming session, then one
/// check. Follows the same rules as <see cref="AnyToneD878OnePassPlan"/>: ascending addresses, each
/// 256KB erase block entered once.
/// </summary>
public sealed class ReferenceDataPlan
{
    private const uint BlockSize = AnyToneD878OnePassPlan.EraseBlockSize;
    private const int SampleSize = 512;

    public IReadOnlyList<EncodedRegion> Regions { get; }
    public long TotalBytes => Regions.Sum(r => (long)r.Data.Length);

    private ReferenceDataPlan(IReadOnlyList<EncodedRegion> regions) => Regions = regions;

    public static bool IsInArea(uint dmrId, CallsignArea area) => area switch
    {
        // The first three digits are the country code; those starting with 2 are Europe.
        CallsignArea.Europe => dmrId / 1_000_000 == 2,
        CallsignArea.UkAndIreland => dmrId / 10_000 is >= 234 and <= 237 or 272,
        _ => true,
    };

    public static ReferenceDataPlan Build(IReadOnlyList<EncodedRegion> talkGroups, IReadOnlyList<EncodedRegion> callsigns)
    {
        var regions = talkGroups.Concat(callsigns).ToList();

        // A shorter list than last time would leave the end of the old index behind. Entering a block
        // erases it, so one blank write clears each index bank that is no longer used.
        var used = regions.Select(r => r.Address / BlockSize).ToHashSet();
        foreach (var bank in CallsignDbEncoder.IndexBankAddresses)
            if (!used.Contains(bank / BlockSize))
                regions.Add(new EncodedRegion($"CallsignDbIndexUnused[0x{bank:x8}]", bank, Enumerable.Repeat((byte)0xFF, 16).ToArray()));

        regions = regions.OrderBy(r => r.Address).ToList();
        for (var i = 0; i < regions.Count; i++)
        {
            var r = regions[i];
            if (r.Address % 16 != 0 || r.Data.Length % 16 != 0 || r.Data.Length == 0)
                throw new InvalidOperationException($"'{r.Name}' isn't aligned to 16 bytes.");
            if ((r.Address + r.Data.Length - 1) / BlockSize != r.Address / BlockSize)
                throw new InvalidOperationException($"'{r.Name}' crosses into the next flash block.");
            if (i > 0 && regions[i - 1].Address / BlockSize == r.Address / BlockSize)
                throw new InvalidOperationException($"'{r.Name}' shares a flash block with '{regions[i - 1].Name}'.");
        }
        return new ReferenceDataPlan(regions);
    }

    /// <summary>Returns the regions that don't read back correctly (none = good). The talkgroup list is
    /// checked in full; the callsign list is far too big for that, so the start and end of every part
    /// is checked. Must run in a NEW session: reads inside the writing session return the old contents.</summary>
    public IReadOnlyList<EncodedRegion> Verify(ReadRadioMemory read, Action<int, int>? onProgress = null)
    {
        var wrong = new List<EncodedRegion>();
        for (var i = 0; i < Regions.Count; i++)
        {
            var r = Regions[i];
            var sampled = r.Name.StartsWith("CallsignDb") && r.Data.Length > SampleSize * 2;
            var ok = sampled
                ? Matches(r, 0, SampleSize) && Matches(r, r.Data.Length - SampleSize, SampleSize)
                : Matches(r, 0, r.Data.Length);
            if (!ok) wrong.Add(r);
            onProgress?.Invoke(i + 1, Regions.Count);
        }
        return wrong;

        bool Matches(EncodedRegion r, int offset, int length) =>
            read(r.Address + (uint)offset, length).AsSpan().SequenceEqual(r.Data.AsSpan(offset, length));
    }
}
