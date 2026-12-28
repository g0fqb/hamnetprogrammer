namespace HamNetProgrammer.Core.Radios.Uniden;

public enum Bc125Modulation { Auto, Am, Fm, Nfm }

/// <summary>
/// One BC125AT/UBC125XLT scanner channel, matching the fields of the CIN command
/// (Uniden "BC125AT PC Protocol V1.01", Appendix C).
/// </summary>
public sealed record Bc125Channel
{
    /// <summary>Valid delay values per the protocol - not a free integer range.</summary>
    public static readonly int[] ValidDelaySeconds = [-10, -5, 0, 1, 2, 3, 4, 5];

    public required int Index { get; init; }              // 1-500
    public required string Name { get; init; }             // max 16 chars
    public required long FrequencyHz { get; init; }         // 25,000,000 - 512,000,000
    public required Bc125Modulation Modulation { get; init; }
    public int ToneCode { get; init; }                      // 0-231, see Bc125ToneCodes
    public int DelaySeconds { get; init; }
    public bool LockedOut { get; init; }
    public bool Priority { get; init; }

    /// <summary>True for a slot the scanner has never had a frequency programmed into.</summary>
    public bool IsEmpty => FrequencyHz == 0;

    public void Validate()
    {
        if (Index is < 1 or > 500)
            throw new ArgumentOutOfRangeException(nameof(Index), Index, "Channel index must be 1-500.");
        if (Name.Length > 16)
            throw new ArgumentException($"Channel name '{Name}' exceeds the 16-character limit.", nameof(Name));
        if (FrequencyHz is < 25_000_000 or > 512_000_000)
            throw new ArgumentOutOfRangeException(nameof(FrequencyHz), FrequencyHz, "Frequency must be 25MHz-512MHz.");
        if (ToneCode is < 0 or > 231)
            throw new ArgumentOutOfRangeException(nameof(ToneCode), ToneCode, "Tone code must be 0-231.");
        if (!ValidDelaySeconds.Contains(DelaySeconds))
            throw new ArgumentOutOfRangeException(nameof(DelaySeconds), DelaySeconds, "Delay must be one of -10,-5,0,1,2,3,4,5.");
    }

    // The scanner moves a frequency to its nearest tuning step: 400.002 comes back as 400.000.
    private const long StepToleranceHz = 2_500;

    /// <summary>True if this, read back from the scanner, is what was written. Auto comes back as the mode the scanner
    /// chose for that band, and a frequency may have moved to the nearest step.</summary>
    public bool IsReadbackOf(Bc125Channel written) =>
        Name == written.Name
        && Math.Abs(FrequencyHz - written.FrequencyHz) <= StepToleranceHz
        && (written.Modulation == Bc125Modulation.Auto || Modulation == written.Modulation);

    /// <summary>Renders the CIN set-command body (without the leading "CIN," or trailing CR).</summary>
    public string ToCinFields() => string.Join(',',
        Index,
        Name,
        Bc125Frequency.ToField(FrequencyHz),
        Modulation.ToString().ToUpperInvariant(),
        ToneCode,
        DelaySeconds,
        LockedOut ? 1 : 0,
        Priority ? 1 : 0);

    /// <summary>
    /// Parses a "CIN,..." response line. NAME is free text and (per the scanner's own character set)
    /// can itself contain a comma, so the fixed-format trailing fields are peeled off the end rather
    /// than assuming a fixed split-by-comma field count.
    /// </summary>
    public static Bc125Channel Parse(string response)
    {
        var fields = response.Split(',');
        if (fields.Length < 9 || fields[0] != "CIN")
            throw new FormatException($"Not a CIN response: '{response}'");

        var index = int.Parse(fields[1]);
        var priority = fields[^1];
        var lockout = fields[^2];
        var delay = fields[^3];
        var tone = fields[^4];
        var mod = fields[^5];
        var frq = fields[^6];
        var name = string.Join(',', fields[2..^6]);

        return new Bc125Channel
        {
            Index = index,
            Name = name,
            FrequencyHz = Bc125Frequency.FromField(frq),
            Modulation = Enum.Parse<Bc125Modulation>(mod, ignoreCase: true),
            ToneCode = int.Parse(tone),
            DelaySeconds = int.Parse(delay),
            LockedOut = lockout == "1",
            Priority = priority == "1",
        };
    }
}
