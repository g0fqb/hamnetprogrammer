using System.Security.Cryptography;
using System.Text.Json;

namespace HamNetProgrammer.Core.Diagnostics;

/// <summary>
/// Remembers the SHA-256 of the last region successfully COMMITTED to a specific named radio (see
/// RadioProfiles), so a routine Write Codeplug can skip re-writing (and re-rebooting for) a region
/// whose freshly-encoded bytes are identical to what's already on the radio. Added 2026-08-16 after
/// real-hardware use showed a single zone edit still cost 15 reboots and ~30 minutes, because every
/// populated channel bank and shared block was rewritten unconditionally regardless of whether it
/// had actually changed.
///
/// Keyed by (RadioProfileName, RegionName), NOT by the AT-D878UV's own device-identify string -
/// that string is a model/firmware label, not a serial number, so it can't tell apart two physical
/// units of the same model (see WriteRadioProfilePickerDialog). This only ever REMOVES writes that
/// would otherwise happen, never adds any, so it cannot itself introduce new flash-corruption risk;
/// the one real risk is a false "unchanged" match against a radio whose actual contents have
/// drifted from what this cache believes (hand-edited from the keypad, a different physical unit of
/// the same model, a restore from elsewhere) - mitigated by the UI's "Force full write" override,
/// and by every entry only ever being recorded once its owning write session's commit is confirmed.
/// A missing, corrupt, or unreadable cache file is always treated as empty, never as an error - that
/// falls back to writing everything (today's slower-but-safe behavior), so a bad cache can only cost
/// time, never cause a wrong skip.
/// </summary>
public sealed class LastWrittenRegionCache
{
    public sealed record Entry(string RadioProfileName, string RegionName, string Sha256Hex, DateTime WrittenAtUtc);

    private readonly string _path;
    private readonly Dictionary<(string Profile, string Region), Entry> _entries;

    private LastWrittenRegionCache(string path, Dictionary<(string, string), Entry> entries)
    {
        _path = path;
        _entries = entries;
    }

    public static LastWrittenRegionCache Load(string path)
    {
        if (!File.Exists(path)) return new LastWrittenRegionCache(path, new());
        try
        {
            var list = JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(path)) ?? [];
            return new LastWrittenRegionCache(path, list.ToDictionary(e => (e.RadioProfileName, e.RegionName)));
        }
        catch
        {
            return new LastWrittenRegionCache(path, new());
        }
    }

    public static string ComputeSha256(byte[] data) => Convert.ToHexString(SHA256.HashData(data));

    /// <summary>True if this exact region, for this exact radio, was last committed with these
    /// exact bytes - i.e. writing it again would be a no-op.</summary>
    public bool Matches(string radioProfileName, string regionName, string sha256Hex) =>
        _entries.TryGetValue((radioProfileName, regionName), out var entry) &&
        string.Equals(entry.Sha256Hex, sha256Hex, StringComparison.OrdinalIgnoreCase);

    /// <summary>Only call this once the write that produced these bytes is confirmed committed -
    /// see the remarks above on why a premature record here is the one way this feature could cause
    /// real harm.</summary>
    public void Record(string radioProfileName, string regionName, string sha256Hex)
    {
        _entries[(radioProfileName, regionName)] = new Entry(radioProfileName, regionName, sha256Hex, DateTime.UtcNow);
        Save();
    }

    /// <summary>Drops every cached entry for one radio - call after anything that makes its actual
    /// contents uncertain from this cache's point of view (a partial/failed write, or a Restore
    /// Radio Memory operation writing bytes this cache never computed hashes for).</summary>
    public void InvalidateProfile(string radioProfileName)
    {
        foreach (var key in _entries.Keys.Where(k => k.Profile == radioProfileName).ToList())
            _entries.Remove(key);
        Save();
    }

    /// <summary>For a restore, which doesn't know which of the user's radios is connected.</summary>
    public void InvalidateAll()
    {
        _entries.Clear();
        Save();
    }

    private void Save()
    {
        var json = JsonSerializer.Serialize(_entries.Values.ToList(), new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_path, json);
    }
}
