namespace HamNetProgrammer.Core.Data;

/// <summary>
/// Shared vocabulary for Zones.TargetRadios - a comma-separated list of RadioProfiles.Name values
/// controlling which radio(s) a zone (and, once a write path filters by zone membership, its
/// member channels) gets written to. Added 2026-07-28 alongside MD-380 support, once the shared
/// Zones/Channels/Contacts library covered two radio families that can't both receive every zone
/// (an MD-380 only holds 1000 channels; the existing AnyTone write path had no concept of "which
/// radio is this zone for" at all before this). Extended 2026-08-16 from a fixed two-tag vocabulary
/// to arbitrary named RadioProfiles rows, once a second physical AnyTone unit made "AnyTone" alone
/// ambiguous between two real radios - see RadioProfiles for the Name/Family split.
///
/// NULL/empty means "not yet tagged" - treated as belonging to every radio, so a zone created
/// before this feature existed (or any zone nobody's gotten around to tagging) keeps being written
/// exactly as before, rather than silently disappearing from a write the moment this shipped.
/// </summary>
public static class ZoneRadioTargets
{
    /// <summary>Family name, not a specific radio - a stand-in default profile Name (see
    /// RadioProfiles' seeding) for setups that have never added a second AnyTone profile.</summary>
    public const string AnyTone = "AnyTone";
    public const string Md380 = "MD380";

    public static HashSet<string> Parse(string? raw) =>
        string.IsNullOrWhiteSpace(raw)
            ? []
            : raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static string Format(IEnumerable<string> tags) => string.Join(",", tags);

    /// <summary>True if untagged (matches every radio, for backward compatibility) or the tag set
    /// explicitly includes this radio.</summary>
    public static bool IncludesRadio(string? raw, string radioTag)
    {
        var tags = Parse(raw);
        return tags.Count == 0 || tags.Contains(radioTag);
    }
}
