namespace HamNetProgrammer.Core.Radios.Uniden;

/// <summary>
/// CTCSS/DCS code table for the BC125AT/UBC125XLT CIN command, transcribed verbatim from
/// Uniden's official "BC125AT PC Protocol V1.01" PDF, Appendix A / CTCSS-DCS Code List.
/// </summary>
public static class Bc125ToneCodes
{
    public const int None = 0;
    public const int Search = 127;
    public const int NoTone = 240;

    // (Tone in Hz*10, device code) - e.g. 670 = 67.0Hz.
    private static readonly (int TenthsHz, int Code)[] Ctcss =
    [
        (670, 64), (693, 65), (719, 66), (744, 67), (770, 68), (797, 69), (825, 70), (854, 71), (885, 72), (915, 73),
        (948, 74), (974, 75), (1000, 76), (1035, 77), (1072, 78), (1109, 79), (1148, 80), (1188, 81), (1230, 82), (1273, 83),
        (1318, 84), (1365, 85), (1413, 86), (1462, 87), (1514, 88), (1567, 89), (1598, 90), (1622, 91), (1655, 92), (1679, 93),
        (1713, 94), (1738, 95), (1773, 96), (1799, 97), (1835, 98), (1862, 99), (1899, 100), (1928, 101), (1966, 102), (1995, 103),
        (2035, 104), (2065, 105), (2107, 106), (2181, 107), (2257, 108), (2291, 109), (2336, 110), (2418, 111), (2503, 112), (2541, 113),
    ];

    // (DCS 3-digit code, device code)
    private static readonly (int DcsCode, int Code)[] Dcs =
    [
        (023, 128), (025, 129), (026, 130), (031, 131), (032, 132), (036, 133), (043, 134), (047, 135), (051, 136), (053, 137),
        (054, 138), (065, 139), (071, 140), (072, 141), (073, 142), (074, 143), (114, 144), (115, 145), (116, 146), (122, 147),
        (125, 148), (131, 149), (132, 150), (134, 151), (143, 152), (145, 153), (152, 154), (155, 155), (156, 156), (162, 157),
        (165, 158), (172, 159), (174, 160), (205, 161), (212, 162), (223, 163), (225, 164), (226, 165), (243, 166), (244, 167),
        (245, 168), (246, 169), (251, 170), (252, 171), (255, 172), (261, 173), (263, 174), (265, 175), (266, 176), (271, 177),
        (274, 178), (306, 179), (311, 180), (315, 181), (325, 182), (331, 183), (332, 184), (343, 185), (346, 186), (351, 187),
        (356, 188), (364, 189), (365, 190), (371, 191), (411, 192), (412, 193), (413, 194), (423, 195), (431, 196), (432, 197),
        (445, 198), (446, 199), (452, 200), (454, 201), (455, 202), (462, 203), (464, 204), (465, 205), (466, 206), (503, 207),
        (506, 208), (516, 209), (523, 210), (526, 211), (532, 212), (546, 213), (565, 214), (606, 215), (612, 216), (624, 217),
        (627, 218), (631, 219), (632, 220), (654, 221), (662, 222), (664, 223), (703, 224), (712, 225), (723, 226), (731, 227),
        (732, 228), (734, 229), (743, 230), (754, 231),
    ];

    /// <summary>Human-readable description of a CIN CTCSS/DCS code, e.g. "CTCSS 100.0Hz" or "DCS 023".</summary>
    public static string Describe(int code)
    {
        if (code == None) return "None";
        if (code == Search) return "Search";
        if (code == NoTone) return "No Tone (CSQ)";

        foreach (var (tenthsHz, c) in Ctcss)
            if (c == code) return $"CTCSS {tenthsHz / 10.0:0.0}Hz";

        foreach (var (dcsCode, c) in Dcs)
            if (c == code) return $"DCS {dcsCode:000}";

        throw new ArgumentOutOfRangeException(nameof(code), code, "Not a valid CIN CTCSS/DCS code (0-231).");
    }

    /// <summary>
    /// Parses a free-text tone value as it might appear in a channel database export - CTCSS as a
    /// bare or Hz-suffixed number ("100.0", "100.0Hz"), DCS as a 3-digit code with a "D"/"DCS" prefix
    /// ("D023", "DCS023", "DCS 023"), or a handful of common "no tone" spellings - into a CIN code.
    /// </summary>
    public static bool TryParse(string? text, out int code)
    {
        code = None;
        if (string.IsNullOrWhiteSpace(text)) return true;

        var value = text.Trim();

        if (value.Equals("none", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("csq", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("carrier", StringComparison.OrdinalIgnoreCase))
        {
            code = None;
            return true;
        }
        if (value.Equals("search", StringComparison.OrdinalIgnoreCase)) { code = Search; return true; }
        if (value.Equals("no tone", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("no_tone", StringComparison.OrdinalIgnoreCase))
        {
            code = NoTone;
            return true;
        }

        var upper = value.ToUpperInvariant();
        if (upper.StartsWith("DCS", StringComparison.Ordinal)) upper = upper[3..];
        else if (upper.StartsWith('D') && upper.Length is 4 && char.IsDigit(upper[1])) upper = upper[1..];
        upper = upper.Trim();

        if (upper.Length is 3 && upper.All(char.IsDigit) && int.TryParse(upper, out var dcsCode))
        {
            foreach (var (dc, c) in Dcs)
                if (dc == dcsCode) { code = c; return true; }
            return false;
        }

        var hzText = value.EndsWith("Hz", StringComparison.OrdinalIgnoreCase) ? value[..^2] : value;
        hzText = hzText.Replace("CTCSS", "", StringComparison.OrdinalIgnoreCase).Trim();
        if (double.TryParse(hzText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var hz))
        {
            var tenths = (int)Math.Round(hz * 10);
            foreach (var (t, c) in Ctcss)
                if (t == tenths) { code = c; return true; }
        }

        return false;
    }
}
