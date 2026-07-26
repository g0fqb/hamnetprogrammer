namespace HamNetProgrammer.Core.Radios.Uniden;

public enum Bc125BacklightEvent { AlwaysOn, AlwaysOff, KeyPress, Squelch, KeyPlusSquelch }
public enum Bc125BandPlan { Usa = 0, Canada = 1 }
public enum Bc125PriorityMode { Off = 0, On = 1, PlusOn = 2, Dnd = 3 }
public enum Bc125CloseCallMode { Off = 0, Priority = 1, Dnd = 2, Only = 3 }

/// <summary>KBP. [LEVEL] is 0=Auto or 99=Off per the spec - not a continuous scale.</summary>
public sealed record Bc125KeyBeepSettings(int Level, bool KeyLocked);

/// <summary>SCO. Shares the same fixed delay enum as <see cref="Bc125Channel.ValidDelaySeconds"/>.</summary>
public sealed record Bc125SearchCloseCallSettings(int DelaySeconds, bool CtcssDcsSearch);

/// <summary>
/// CLC. NOTE: <see cref="UnlockedForScan"/> maps to the CLC command's own LOUT field, whose polarity
/// is 0:Lockout / 1:Unlocked - the OPPOSITE of the LOUT field in the CIN (channel) command, which is
/// 0:Unlocked / 1:Lockout. Same field name, same document, inverted meaning between commands.
/// </summary>
public sealed record Bc125CloseCallSettings(
    Bc125CloseCallMode Mode,
    bool AlertBeep,
    bool AlertLight,
    bool VhfLow,
    bool CivilAir,
    bool VhfHigh,
    bool MilitaryAir,
    bool Uhf,
    bool UnlockedForScan);

/// <summary>SSG. Ten fixed service-search categories, always in this order on the wire.</summary>
public sealed record Bc125ServiceSearchBanks(
    bool Police,
    bool FireEmergency,
    bool HamRadio,
    bool Marine,
    bool Railroad,
    bool CivilAir,
    bool MilitaryAir,
    bool CbRadio,
    bool FrsGmrsMurs,
    bool Racing);

/// <summary>CSP. Index 1-10; limits are real frequencies in Hz (same 100Hz-unit wire encoding as CIN's FRQ).</summary>
public sealed record Bc125CustomSearchRange(int Index, long LowerLimitHz, long UpperLimitHz);

/// <summary>Shared FRQ-style wire encoding used by CIN, GLF/LOF/ULF, and CSP - frequency in 100Hz units.</summary>
internal static class Bc125Frequency
{
    public static string ToField(long hz) => (hz / 100).ToString("D7");
    public static long FromField(string field) => long.Parse(field) * 100;
}

internal static class Bc125BitField
{
    /// <summary>
    /// SCG/SSG/CSG encode "enabled" as bit 0 and "disabled" as bit 1 ("0:valid / 1:invalid" per spec) -
    /// inverted from the intuitive reading. This converts to/from a plain "is enabled" bool so callers
    /// never have to think about the wire polarity.
    /// </summary>
    public static string EncodeEnabledAsInvertedBits(IReadOnlyList<bool> enabled) =>
        string.Concat(enabled.Select(e => e ? '0' : '1'));

    public static bool[] DecodeInvertedBitsAsEnabled(string field) =>
        field.Select(c => c == '0').ToArray();

    public static string EncodeOnAsBits(IReadOnlyList<bool> on) =>
        string.Concat(on.Select(o => o ? '1' : '0'));

    public static bool[] DecodeBitsAsOn(string field) =>
        field.Select(c => c == '1').ToArray();
}
