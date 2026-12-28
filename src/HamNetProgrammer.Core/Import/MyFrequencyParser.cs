using System.Globalization;
using System.Text.RegularExpressions;
using HamNetProgrammer.Core.Radios.Uniden;

namespace HamNetProgrammer.Core.Import;

/// <summary>A frequency the user found themselves, as opposed to one from a downloaded list.</summary>
public sealed record MyFrequency(string Name, long FrequencyHz, Bc125Modulation Modulation, string Group = "", string Notes = "");

/// <summary>
/// Reads frequencies typed or pasted one per line, in whatever column order they come in: the frequency is the
/// field that looks like one, the mode is AM/FM/NFM/Auto, and the text left over is [group,] name [, notes].
/// Columns are split on tabs (Excel, web tables), else semicolons or commas, else runs of two or more spaces. A line with only
/// single spaces has no way to tell a group from a name, so all of its text is the name.
/// </summary>
public static partial class MyFrequencyParser
{
    public const int MaxNameLength = 16;

    /// <param name="Problem">Why the line can't be added, or null if it can.</param>
    /// <param name="Remark">Something the user should know about a line that can be added.</param>
    public sealed record ParsedLine(string Text, MyFrequency? Frequency, string? Problem, string? Remark);

    [GeneratedRegex(@"^(\d{2,3}(?:\.\d{1,6})?)\s*(?:MHz)?$", RegexOptions.IgnoreCase)]
    private static partial Regex FrequencyPattern();

    [GeneratedRegex(@" {2,}")]
    private static partial Regex WideGap();

    public static List<ParsedLine> Parse(string text) => text
        .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
        .Where(l => l.Trim().Length > 0)
        .Select(ParseLine)
        .ToList();

    /// <summary>MHz as typed, to Hz. Null if it isn't a frequency the scanner can hold.</summary>
    public static long? ParseMHz(string text)
    {
        var match = FrequencyPattern().Match(text.Trim());
        if (!match.Success || !decimal.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var mhz)) return null;
        var hz = (long)Math.Round(mhz * 10_000m) * 100; // the scanner stores 100 Hz steps
        return hz is >= 25_000_000 and <= 512_000_000 ? hz : null;
    }

    /// <summary>NFM becomes Auto: the scanner doesn't keep NFM as a separate setting (see UkafgChannelCsvImporter).</summary>
    public static Bc125Modulation? ParseMode(string text) => text.Trim().ToUpperInvariant() switch
    {
        "AM" => Bc125Modulation.Am,
        "FM" or "WFM" => Bc125Modulation.Fm,
        "NFM" or "AUTO" => Bc125Modulation.Auto,
        _ => null,
    };

    private static ParsedLine ParseLine(string line)
    {
        line = line.Replace('\u00a0', ' ').Trim();
        var columns = Split(line, out var columnsAreCertain);

        // Without real columns, "Channel 45" must not be read as 45 MHz, so insist on a decimal point there.
        var frequencyAt = Array.FindIndex(columns, c => c.Contains('.') && ParseMHz(c) is not null);
        if (frequencyAt < 0 && columnsAreCertain) frequencyAt = Array.FindIndex(columns, c => ParseMHz(c) is not null);
        if (frequencyAt < 0)
            return new ParsedLine(line, null, "no frequency between 25 and 512 MHz", null);
        var hz = ParseMHz(columns[frequencyAt])!.Value;

        // The mode nearest after the frequency, else one anywhere.
        var modeAt = Array.FindIndex(columns, frequencyAt + 1, c => ParseMode(c) is not null);
        if (modeAt < 0) modeAt = Array.FindIndex(columns, c => ParseMode(c) is not null);
        var mode = modeAt < 0 ? Bc125Modulation.Auto : ParseMode(columns[modeAt])!.Value;

        // Printed lists often give base then mobile. The base is the one kept, with a different mobile in the notes.
        var pairAt = frequencyAt + 1 < columns.Length && columns[frequencyAt + 1].Contains('.') && ParseMHz(columns[frequencyAt + 1]) is not null ? frequencyAt + 1 : -1;
        var words = columns.Where((c, i) => i != frequencyAt && i != modeAt && i != pairAt && c.Length > 0
            && !c.Equals("MHz", StringComparison.OrdinalIgnoreCase)).ToList();
        string group = "", notes = "", name;
        if (!columnsAreCertain) name = string.Join(' ', words);
        else
        {
            if (words.Count >= 2) { group = words[0]; words.RemoveAt(0); }
            name = words.FirstOrDefault() ?? "";
            notes = string.Join(", ", words.Skip(1));
        }

        string? remark = null;
        if (name.Length == 0) name = (hz / 1_000_000m).ToString("0.000###", CultureInfo.InvariantCulture);
        if (name.Length > MaxNameLength)
        {
            notes = notes.Length > 0 ? $"{name}, {notes}" : name;
            remark = $"name shortened from \"{name}\"";
            name = name[..MaxNameLength].TrimEnd();
        }
        if (pairAt >= 0 && ParseMHz(columns[pairAt]) is { } pairHz && pairHz != hz)
        {
            var paired = $"Paired with {(pairHz / 1_000_000m).ToString("0.000###", CultureInfo.InvariantCulture)} MHz";
            notes = notes.Length > 0 ? $"{notes}. {paired}" : paired;
        }
        return new ParsedLine(line, new MyFrequency(name, hz, mode, group, notes), null, remark);
    }

    private static string[] Split(string line, out bool columnsAreCertain)
    {
        columnsAreCertain = true;
        string[] parts =
            line.Contains('\t') ? line.Split('\t') :
            line.Contains(';') ? line.Split(';') :
            line.Contains(',') ? line.Split(',') :
            WideGap().IsMatch(line) ? WideGap().Split(line) : [];
        if (parts.Length == 0)
        {
            columnsAreCertain = false;
            parts = line.Split(' ');
        }
        return parts.Select(p => p.Trim().Trim('"').Trim()).ToArray();
    }
}
