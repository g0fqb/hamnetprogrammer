using System.Globalization;

namespace HamNetProgrammer.Core.Radios.AtsMini;

/// <summary>Mode codes as used in H.J. Berndt's memory lines. All four confirmed on real hardware
/// (ATS-Mini V4, HJB firmware build Oct 1 2026) and against the examples on his firmware page.</summary>
public enum AtsMiniMode { Fm = 0, Lsb = 1, Usb = 2, Am = 3 }

/// <summary>
/// One memory slot in H.J. Berndt's ATS-Mini firmware ("pocketSI4735DualCoreDecoder",
/// hjberndt.de/dvb). Wire format per line is <c>slot,freq,band,mode,bfo</c>, e.g.
/// <c>18,03741,19,1,1800</c>:
/// - slot: 1-64
/// - freq: 5 digits, zero-padded. kHz for LW/MW/SW; 10 kHz units for FM (08880 = 88.80 MHz)
/// - band: index into the firmware's band table (see <see cref="AtsMiniBands"/>)
/// - mode: <see cref="AtsMiniMode"/>
/// - bfo: SSB BFO offset in Hz, may be negative
///
/// This is the HJB firmware's format only - the open-source esp32-si4732/ats-mini firmware has a
/// different serial protocol and memory layout, and nothing here applies to it.
/// </summary>
public sealed record AtsMiniMemory
{
    public const int MinSlot = 1;
    public const int MaxSlot = 64;

    /// <summary>Storing this frequency frees a slot - documented on the HJB page and confirmed on
    /// real hardware: the slot drops out of the next export.</summary>
    public const int FreeSlotFrequency = 9999;

    public required int Slot { get; init; }
    /// <summary>Raw wire value: kHz for AM/SSB, 10 kHz units for FM.</summary>
    public required int Frequency { get; init; }
    public required int Band { get; init; }
    public required AtsMiniMode Mode { get; init; }
    public int Bfo { get; init; }

    public bool IsFm => Mode == AtsMiniMode.Fm;

    /// <summary>Human-readable frequency, e.g. "88.80 MHz" or "5895 kHz".</summary>
    public string FrequencyDisplay => IsFm
        ? (Frequency / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " MHz"
        : Frequency.ToString(CultureInfo.InvariantCulture) + " kHz";

    public string ModeDisplay => Mode.ToString().ToUpperInvariant();

    public string BandDisplay => AtsMiniBands.NameOf(Band);

    public string SlotDisplay => Slot.ToString("00", CultureInfo.InvariantCulture);

    /// <summary>Builds an AM/SSB memory in the ALL band (19), the band HJB's own examples use for
    /// everything outside FM.</summary>
    public static AtsMiniMemory ForKhz(int slot, int khz, AtsMiniMode mode, int bfo = 0)
    {
        if (mode == AtsMiniMode.Fm)
            throw new ArgumentException("Use ForFmMhz for FM memories.", nameof(mode));
        return new AtsMiniMemory { Slot = slot, Frequency = khz, Band = AtsMiniBands.All, Mode = mode, Bfo = bfo };
    }

    public static AtsMiniMemory ForFmMhz(int slot, double mhz) =>
        new() { Slot = slot, Frequency = (int)Math.Round(mhz * 100), Band = AtsMiniBands.Vhf, Mode = AtsMiniMode.Fm };

    public void Validate()
    {
        if (Slot is < MinSlot or > MaxSlot)
            throw new ArgumentOutOfRangeException(nameof(Slot), Slot, $"Slot must be {MinSlot}-{MaxSlot}.");
        if (!Enum.IsDefined(Mode))
            throw new ArgumentOutOfRangeException(nameof(Mode), Mode, "Unknown mode.");
        if (IsFm && Frequency is < 6400 or > 10800)
            throw new ArgumentOutOfRangeException(nameof(Frequency), Frequency, "FM frequency must be 64.00-108.00 MHz.");
        if (!IsFm && Frequency is < 150 or > 30000)
            throw new ArgumentOutOfRangeException(nameof(Frequency), Frequency, "AM/SSB frequency must be 150-30000 kHz.");
        if (Band is < 0 or > 99)
            throw new ArgumentOutOfRangeException(nameof(Band), Band, "Band index out of range.");
    }

    /// <summary>Renders the wire line, e.g. "21,05895,19,3,0".</summary>
    public string ToLine() => string.Create(CultureInfo.InvariantCulture,
        $"{Slot:00},{Frequency:00000},{Band},{(int)Mode},{Bfo}");

    /// <summary>Parses one wire line. Returns null for anything that isn't a memory line (the
    /// export is interleaved with whatever unsolicited status output the radio is producing).</summary>
    public static AtsMiniMemory? TryParse(string line)
    {
        var parts = line.Trim().Split(',');
        if (parts.Length != 5) return null;
        if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var slot)
            || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var freq)
            || !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var band)
            || !int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var mode)
            || !int.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var bfo))
            return null;
        if (slot is < MinSlot or > MaxSlot || !Enum.IsDefined((AtsMiniMode)mode)) return null;
        return new AtsMiniMemory { Slot = slot, Frequency = freq, Band = band, Mode = (AtsMiniMode)mode, Bfo = bfo };
    }

    /// <summary>Parses a memory file in the radio's own export/import format: first line "9999",
    /// then one memory per line. Blank lines and lines starting with '#' are ignored, so a file can
    /// carry station-name comments that never reach the radio.</summary>
    public static (List<AtsMiniMemory> Memories, List<string> Warnings) ParseFile(IEnumerable<string> lines)
    {
        var memories = new List<AtsMiniMemory>();
        var warnings = new List<string>();
        var lineNo = 0;
        foreach (var raw in lines)
        {
            lineNo++;
            var line = raw.Split('#')[0].Trim();
            if (line.Length == 0 || line == "9999") continue;
            var memory = TryParse(line);
            if (memory is null)
            {
                warnings.Add($"Line {lineNo}: not a memory line, skipped: '{raw.Trim()}'");
                continue;
            }
            if (memories.Any(m => m.Slot == memory.Slot))
            {
                warnings.Add($"Line {lineNo}: slot {memory.Slot} appears more than once - the later line wins.");
                memories.RemoveAll(m => m.Slot == memory.Slot);
            }
            memories.Add(memory);
        }
        return (memories.OrderBy(m => m.Slot).ToList(), warnings);
    }

    public static IEnumerable<string> ToFileLines(IEnumerable<AtsMiniMemory> memories) =>
        new[] { "9999" }.Concat(memories.OrderBy(m => m.Slot).Select(m => m.ToLine()));
}

/// <summary>
/// Band indices in the HJB firmware's band table. Only <see cref="Vhf"/> (0), <see cref="Lw"/>
/// (1) and <see cref="All"/> (19) are confirmed - from HJB's published export examples and from
/// memories written and read back on real hardware. The other names follow the classic
/// SI4735 "ALL_IN_ONE" table order and match the strings in the firmware image, but have not been
/// individually checked, so this app never writes them - it only preserves whatever band a memory
/// read from the radio already had.
/// </summary>
public static class AtsMiniBands
{
    public const int Vhf = 0;
    public const int Lw = 1;
    public const int All = 19;

    private static readonly string[] Names =
    [
        "VHF", "LW", "MW1", "MW2", "MW3", "80M", "SW1", "SW2", "SW3", "SW4",
        "SW5", "SW6", "20M", "SW7", "SW8", "15M", "SW9", "CB", "10M", "ALL",
    ];

    public static string NameOf(int band) => band >= 0 && band < Names.Length ? Names[band] : band.ToString(CultureInfo.InvariantCulture);
}
