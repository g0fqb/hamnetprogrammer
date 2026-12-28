using System.Text;
using HamNetProgrammer.Core.Radios.Uniden;

namespace HamNetProgrammer.Core.Import;

/// <summary>
/// Imports UKAFG downloads into Bc125Channel records ready to write to a BC125AT/UBC125XLT. Takes the "UBC125XLT"
/// scanner export (Frequency RAW,Modulation,Name/Alpha Tag) and the plain "CSV File" ones, whose columns differ by list:
/// Active Mil (Freq (Hz),User,Mode), Common (Frequency (Hz),Short Name,Mode) and Squawker (the same with no Mode).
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
    /// <param name="Details">For each channel, the list's fuller description of who or where it is, or empty.</param>
    public sealed record ImportResult(IReadOnlyList<Bc125Channel> Channels, IReadOnlyList<string> Warnings, IReadOnlyList<string> Details);

    /// <param name="forLibrary">Read every row, however many. The channels aren't for particular scanner slots, so they all get startIndex.</param>
    public static ImportResult Import(
        string csvPath,
        int startIndex = 1,
        int maxIndex = 500,
        int defaultDelaySeconds = 2,
        int defaultToneCode = Bc125ToneCodes.None,
        bool defaultLockedOut = false,
        bool defaultPriority = false,
        bool forLibrary = false)
    {
        if (maxIndex is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(maxIndex), maxIndex, "maxIndex must be 1-500.");
        if (startIndex < 1 || startIndex > maxIndex) throw new ArgumentOutOfRangeException(nameof(startIndex), startIndex, "startIndex must be 1-maxIndex.");

        var lines = ExcelRows.IsExcel(csvPath) ? ExcelRows.Read(csvPath)
            : ReadAllLinesSharingAccess(csvPath).Select(l => string.IsNullOrWhiteSpace(l) ? [] : SplitCsvLine(l)).ToList();
        if (lines.Count == 0)
            throw new InvalidOperationException("That file is empty.");

        var header = lines[0];
        var columnIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < header.Length; i++)
        {
            var name = header[i].Trim();
            if (name.Length > 0 && !columnIndex.ContainsKey(name))
                columnIndex[name] = i;
        }

        string? First(params string[] names) => names.FirstOrDefault(columnIndex.ContainsKey);
        var rawColumn = First("Frequency RAW");
        var frequencyColumn = rawColumn ?? First("Freq (Hz)", "Frequency (Hz)");
        // Common's "User" is an organisation, so Short Name comes first.
        var nameColumn = First("Name/Alpha Tag", "Short Name", "User", "Company");
        var modeColumn = First("Modulation", "Mode");
        var detailColumn = First("Full Name", "Description", "Address");
        if (frequencyColumn is null || nameColumn is null)
            throw new InvalidOperationException(
                "This isn't a frequency list from UKAFG that this app knows. On the UKAFG website press Export and choose CSV File or Excel File. For your own list, use Paste a List.");

        string Get(string[] fields, string column) =>
            columnIndex.TryGetValue(column, out var idx) && idx < fields.Length ? fields[idx].Trim() : "";

        var warnings = new List<string>();
        var channels = new List<Bc125Channel>();
        var details = new List<string>();
        var index = startIndex;
        var nfmToAutoCount = 0;
        var shortened = 0;
        var otherModes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var lineIndex = 1; lineIndex < lines.Count; lineIndex++)
        {
            var fields = lines[lineIndex];
            if (fields.Length < 2) continue;

            if (index > maxIndex)
            {
                warnings.Add($"Line {lineIndex + 1}: reached channel {maxIndex} (import range limit) - remaining rows were not imported.");
                break;
            }

            var rawText = Get(fields, frequencyColumn);
            if (!long.TryParse(rawText, out var raw))
            {
                warnings.Add($"Line {lineIndex + 1}: could not parse frequency '{rawText}', skipped.");
                continue;
            }
            var frequencyHz = rawColumn is not null ? raw * 100 : (long)Math.Round(raw / 100.0) * 100; // the scanner stores 100 Hz steps

            var modText = modeColumn is null ? "Auto" : Get(fields, modeColumn);
            Bc125Modulation modulation;
            if (modText.Equals("NFM", StringComparison.OrdinalIgnoreCase))
            {
                modulation = Bc125Modulation.Auto;
                nfmToAutoCount++;
            }
            else if (!Enum.TryParse(modText, ignoreCase: true, out modulation))
            {
                otherModes[modText] = otherModes.GetValueOrDefault(modText) + 1;
                modulation = Bc125Modulation.Auto;
            }

            var name = Get(fields, nameColumn);
            if (name.Length > 16)
            {
                shortened++;
                name = name[..16].TrimEnd();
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
                details.Add(detailColumn is null ? "" : Get(fields, detailColumn));
                if (!forLibrary) index++;
            }
            catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
            {
                warnings.Add($"Line {lineIndex + 1}: {ex.Message}, skipped.");
            }
        }

        foreach (var (mode, count) in otherModes)
            warnings.Add($"{count} listed as '{mode}', which the scanner has no setting for, so they are set to Auto. It can't decode digital voice.");
        if (shortened > 0) warnings.Add($"{shortened} name(s) shortened to the scanner's 16 letters.");
        if (nfmToAutoCount > 0)
            warnings.Add(
                $"{nfmToAutoCount} listed as NFM are set to Auto, because the scanner doesn't keep NFM as a separate setting.");

        return new ImportResult(channels, warnings, details);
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
