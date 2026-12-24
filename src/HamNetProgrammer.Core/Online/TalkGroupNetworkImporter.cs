using System.Net.Http;
using System.Text.Json;

namespace HamNetProgrammer.Core.Online;

/// <summary>One network's name for a DmrId, as published by that network.</summary>
public sealed record NetworkTalkGroup(long DmrId, string Name, string Network);

/// <summary>
/// Downloads every network's talkgroup list. The HamNetProgrammer server is the master copy, so a
/// network can be added or its source changed there without a new app release. If the server can't
/// be reached, the lists come straight from the networks instead. Read-only - nothing here touches
/// a database (see NetworkDirectory for the stored copy).
///
/// The same DmrId can legitimately appear once per network, each with its own name. These lists are
/// deliberately never bulk-imported into Contacts: Contacts is what gets written to the radio, and
/// importing every network at once is what took the on-radio list to 5,721 entries and froze an
/// AT-D878UV on 2026-07-20.
/// </summary>
public static class TalkGroupNetworkImporter
{
    private const string ServerUrl = "https://api-production-8765.up.railway.app/v1/talkgroups";
    private const string BrandmeisterUrl = "https://api.brandmeister.network/v2/talkgroup";
    private const string TgifUrl = "https://api.tgif.network/dmr/talkgroups/csv";
    // Only served over plain HTTP, and refuses requests that have no browser-style User-Agent.
    private const string FreeDmrUrl = "http://downloads.freedmr.uk/downloads/talkgroup_ids.json";

    /// <summary>Fetches every network's list. A network that cannot be reached is simply missing
    /// from the result; throws only if none of them could be reached.</summary>
    public static async Task<List<NetworkTalkGroup>> FetchAsync(HttpClient? httpClient = null)
    {
        var client = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        try
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var served = ParseServer(await client.GetStringAsync(ServerUrl, cts.Token));
                if (served.Count > 0) return served;
            }
            catch
            {
                // Server down or still starting - fall through to the networks themselves.
            }

            var errors = new List<Exception>();
            async Task<List<NetworkTalkGroup>> Try(string url, string network, Func<string, IEnumerable<(long, string)>> parse)
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, url);
                    request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
                    using var response = await client.SendAsync(request);
                    response.EnsureSuccessStatusCode();
                    return Clean(parse(await response.Content.ReadAsStringAsync()), network);
                }
                catch (Exception ex)
                {
                    lock (errors) errors.Add(ex);
                    return [];
                }
            }

            var lists = await Task.WhenAll(
                Try(BrandmeisterUrl, NetworkDirectory.Brandmeister, ParseBrandmeister),
                Try(TgifUrl, NetworkDirectory.Tgif, ParseTgif),
                Try(FreeDmrUrl, NetworkDirectory.FreeDmr, ParseFreeDmr));

            var all = lists.SelectMany(l => l).ToList();
            if (all.Count == 0) throw new HttpRequestException("No network's talkgroup list could be downloaded.", errors.FirstOrDefault());
            return all;
        }
        finally
        {
            if (httpClient is null) client.Dispose();
        }
    }

    private static List<NetworkTalkGroup> Clean(IEnumerable<(long DmrId, string Name)> entries, string network) =>
        entries.Where(e => e.DmrId > 0 && !string.IsNullOrWhiteSpace(e.Name))
            .DistinctBy(e => e.DmrId)
            .Select(e => new NetworkTalkGroup(e.DmrId, e.Name.Trim(), network))
            .ToList();

    // {"talkgroups":[{"dmr_id":91,"name":"World-wide","network":"Brandmeister"}, ...]}
    private static List<NetworkTalkGroup> ParseServer(string body)
    {
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.GetProperty("talkgroups").EnumerateArray()
            .Select(t => (Id: t.GetProperty("dmr_id").GetInt64(), Name: t.GetProperty("name").GetString() ?? "", Network: t.GetProperty("network").GetString() ?? ""))
            .Where(t => t.Network.Length > 0)
            .GroupBy(t => t.Network)
            .SelectMany(g => Clean(g.Select(t => (t.Id, t.Name)), g.Key))
            .ToList();
    }

    // {"91":"World-wide", ...}
    private static IEnumerable<(long, string)> ParseBrandmeister(string body)
    {
        using var doc = JsonDocument.Parse(body);
        var entries = new List<(long, string)>();
        foreach (var p in doc.RootElement.EnumerateObject())
            if (long.TryParse(p.Name, out var id) && p.Value.ValueKind == JsonValueKind.String)
                entries.Add((id, p.Value.GetString()!));
        return entries;
    }

    // Header line, then "number,name" - the name may be quoted.
    private static IEnumerable<(long, string)> ParseTgif(string body)
    {
        foreach (var line in body.Split('\n').Skip(1))
        {
            var comma = line.IndexOf(',');
            if (comma <= 0 || !long.TryParse(line[..comma].Trim().Trim('"'), out var id)) continue;
            var name = line[(comma + 1)..].Trim();
            if (name.Length >= 2 && name[0] == '"' && name[^1] == '"') name = name[1..^1].Replace("\"\"", "\"");
            yield return (id, name);
        }
    }

    // {"results":[{"tgid":91,"callsign":"Worldwide"}, ...]} - "callsign" is the talkgroup's name.
    private static IEnumerable<(long, string)> ParseFreeDmr(string body)
    {
        using var doc = JsonDocument.Parse(body);
        var entries = new List<(long, string)>();
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            if (r.TryGetProperty("tgid", out var tg) && tg.ValueKind == JsonValueKind.Number && tg.TryGetInt64(out var id)
                && r.TryGetProperty("callsign", out var name) && name.ValueKind == JsonValueKind.String)
                entries.Add((id, name.GetString()!));
        return entries;
    }
}
