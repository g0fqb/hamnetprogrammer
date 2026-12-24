using HamNetProgrammer.Core.Data;
using HamNetProgrammer.Core.Online;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>Downloads the networks' talkgroup lists once per app session, stores them (see
/// NetworkDirectory) and shares them between TalkGroupPicker and ContactsPage. With no connection
/// the stored copy from last time is used. Never adds anything to Contacts, so a refresh cannot
/// change what gets written to a radio.</summary>
public static class NetworkTalkGroupCache
{
    private static List<NetworkTalkGroup>? _cache;
    private static Task<List<NetworkTalkGroup>>? _fetchInFlight;

    public static Task<List<NetworkTalkGroup>> GetAsync()
    {
        if (_cache is { } cached) return Task.FromResult(cached);
        _fetchInFlight ??= FetchAndStoreAsync();
        return _fetchInFlight;

        static async Task<List<NetworkTalkGroup>> FetchAndStoreAsync()
        {
            try
            {
                var fetched = await TalkGroupNetworkImporter.FetchAsync();
                using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
                NetworkDirectory.Save(db, fetched);
                _cache = NetworkDirectory.Load(db);
                App.LogPublic($"Talkgroup lists refreshed: {string.Join(", ", fetched.GroupBy(t => t.Network).Select(g => $"{g.Key} {g.Count()}"))}.");
                return _cache;
            }
            catch (Exception ex)
            {
                // Let a later call try again.
                _fetchInFlight = null;
                App.LogPublic($"Talkgroup list refresh failed (non-fatal, using the stored lists): {ex.Message}");
                try
                {
                    using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
                    return NetworkDirectory.Load(db);
                }
                catch
                {
                    return [];
                }
            }
        }
    }
}
