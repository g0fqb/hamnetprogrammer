using System.Text;
using HamNetProgrammer.Core.Radios.Uniden;

namespace HamNetProgrammer.Core.Import;

/// <summary>
/// Imports UKAFG's "UBC125XLT" scanner export (Frequency RAW,Modulation,Name/Alpha Tag) into
/// Bc125Channel records ready to write to a BC125AT/UBC125XLT.
///
/// UKAFG's "RAW" frequency is already in the scanner's own 100Hz-unit wire encoding (e.g. 4595250
/// = 459.525000MHz), and names already come pre-truncated to the scanner's 16-character limit - this
/// export was clearly built against the same protocol, so no unit conversion is needed. Tone, delay,
/// lockout, and priority aren't in the CSV at all; every imported channel gets the same caller-supplied
/// defaults (no tone, 2s delay, unlocked, non-priority, unless overridden).
///
/// CSV "NFM" is written as Modulation.Auto, not Modulation.Nfm - confirmed on a real UBC125XLT
/// (firmware 1.00.06, 2026-07-26) that CIN never reports NFM back as distinct from FM/AM; writing
/// literal Nfm and writing Auto produced byte-identical readback in every band tested. Auto is
/// simpler and is what the Owner's Manual documents as the scanner's own default.
/// </summary>
public static class UkafgChannelCsvImporter
{
    public sealed record ImportResult(IReadOnlyList<Bc125Channel> Channels, IReadOnlyList<string> Warnings);

    public static ImportResult Import(
        string csvPath,
        int startIndex = 1,
        int maxIndex = 500,
        int defaultDelaySeconds = 2,
        int defaultToneCode = Bc125ToneCodes.None,
        bool defaultLockedOut = false,
        bool defaultPriority = false)
    {
        if (maxIndex is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(maxIndex), maxIndex, "maxIndex must be 1-500.");
        if (startIndex < 1 || startIndex > maxIndex) throw new ArgumentOutOfRangeException(nameof(startIndex), startIndex, "startIndex must be 1-maxIndex.");

        var lines = ReadAllLinesSharingAccess(csvPath);
        if (lines.Length == 0)
            throw new InvalidOperationException("CSV file is empty.");

        var header = SplitCsvLine(lines[0]);
        var columnIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < header.Length; i++)
        {
            var name = header[i].Trim();
            if (name.Length > 0 && !columnIndex.ContainsKey(name))
                columnIndex[name] = i;
        }

        foreach (var required in new[] { "Frequency RAW", "Modulation", "Name/Alpha Tag" })
            if (!columnIndex.ContainsKey(required))
                throw new InvalidOperationException(
                    $"Expected a '{required}' column - this doesn't look like a UKAFG UBC125XLT export.");

        string Get(string[] fields, string column) =>
            columnIndex.TryGetValue(column, out var idx) && idx < fields.Length ? fields[idx].Trim() : "";

        var warnings = new List<string>();
        var channels = new List<Bc125Channel>();
        var index = startIndex;
        var nfmToAutoCount = 0;

        for (var lineIndex = 1; lineIndex < lines.Length; lineIndex++)
        {
            var line = lines[lineIndex];
            if (string.IsNullOrWhiteSpace(line)) continue;
            var fields = SplitCsvLine(line);
            if (fields.Length < 2) continue;

            if (index > maxIndex)
            {
                warnings.Add($"Line {lineIndex + 1}: reached channel {maxIndex} (import range limit) - remaining rows were not imported.");
                break;
            }

            var rawText = Get(fields, "Frequency RAW");
            if (!long.TryParse(rawText, out var raw))
            {
                warnings.Add($"Line {lineIndex + 1}: could not parse frequency '{rawText}', skipped.");
                continue;
            }
            var frequencyHz = raw * 100;

            var modText = Get(fields, "Modulation");
            Bc125Modulation modulation;
            if (modText.Equals("NFM", StringComparison.OrdinalIgnoreCase))
            {
                modulation = Bc125Modulation.Auto;
                nfmToAutoCount++;
            }
            else if (!Enum.TryParse(modText, ignoreCase: true, out modulation))
            {
                warnings.Add($"Line {lineIndex + 1}: unrecognized modulation '{modText}', defaulted to Auto.");
                modulation = Bc125Modulation.Auto;
            }

            var name = Get(fields, "Name/Alpha Tag");
            if (name.Length > 16)
            {
                warnings.Add($"Line {lineIndex + 1}: name '{name}' exceeds 16 chars, truncated.");
                name = name[..16];
            }

            try
            {
                var channel = new Bc125Channel
                {
                    Index = index,
                    Name = name,
                    FrequencyHz = frequencyHz,
                    Modulation = modulation,
                    ToneCode = defaultToneCode,
                    DelaySeconds = defaultDelaySeconds,
                    LockedOut = defaultLockedOut,
                    Priority = defaultPriority,
                };
                channel.Validate();
                channels.Add(channel);
                index++;
            }
            catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
            {
                warnings.Add($"Line {lineIndex + 1}: {ex.Message}, skipped.");
            }
        }

        if (nfmToAutoCount > 0)
            warnings.Add(
                $"{nfmToAutoCount} channel(s) requested NFM - written as Auto (see class remarks: this scanner " +
                "doesn't preserve NFM as distinct from Auto/FM over CIN).");

        return new ImportResult(channels, warnings);
    }

    private static string[] ReadAllLinesSharingAccess(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
            lines.Add(line);
        return lines.ToArray();
    }

    private static string[] SplitCsvLine(string line)
    {
        var fields = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                    else inQuotes = false;
                }
                else current.Append(c);
            }
            else
            {
                if (c == '"') inQuotes = true;
                else if (c == ',') { fields.Add(current.ToString()); current.Clear(); }
                else current.Append(c);
            }
        }
        fields.Add(current.ToString());
        return fields.ToArray();
    }
}
