using System.IO.Ports;

namespace HamNetProgrammer.Core.Radios.Uniden;

public sealed class Bc125ProtocolException(string message) : Exception(message);

/// <summary>
/// Implements the Uniden BC125AT/UBC125XLT ASCII PC programming protocol, per Uniden's official
/// "BC125AT PC Protocol V1.01" PDF (published for free, as-is, for third-party developers).
/// The UBC125XLT (UK/AU market) is the same hardware and command set under a different model name.
///
/// The protocol is strictly request/response, one command in flight at a time (spec Note 1) - unlike
/// the D878's binary transport there's no session handshake beyond PRG/EPG, and no inter-command
/// delay is required.
/// </summary>
public sealed class Bc125Transport : IDisposable
{
    private readonly SerialPort _port;

    public Bc125Transport(string portName, int baudRate = 9600)
    {
        _port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
        {
            NewLine = "\r",
            ReadTimeout = 2000,
            WriteTimeout = 2000,
        };
    }

    public bool IsOpen => _port.IsOpen;

    public void Open() => _port.Open();

    public void Close()
    {
        try
        {
            if (_port.IsOpen) _port.Close();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void Dispose() => Close();

    /// <summary>
    /// Enters Program Mode. Required before any channel read/write/delete command; the scanner
    /// rejects those with NG while out of Program Mode. Invalid while the scanner is in its own
    /// Menu Mode, Direct Entry, or Quick Save - PRG,NG comes back in that case, not a timeout.
    /// </summary>
    public void EnterProgramMode()
    {
        var response = SendRaw("PRG");
        if (response != "PRG,OK")
            throw new Bc125ProtocolException($"Scanner refused to enter Program Mode: '{response}'.");
    }

    /// <summary>Exits Program Mode back to Scan Hold Mode.</summary>
    public void ExitProgramMode()
    {
        var response = SendRaw("EPG");
        if (response != "EPG,OK")
            throw new Bc125ProtocolException($"Unexpected response exiting Program Mode: '{response}'.");
    }

    /// <summary>Returns the model string, e.g. "BC125AT" (same firmware family reports this for UBC125XLT too).</summary>
    public string GetModel() => StripPrefix(SendRaw("MDL"), "MDL,");

    public string GetFirmwareVersion() => StripPrefix(SendRaw("VER"), "VER,");

    /// <summary>Reads one channel slot. Check <see cref="Bc125Channel.IsEmpty"/> on the result.</summary>
    public Bc125Channel ReadChannel(int index)
    {
        if (index is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(index), index, "Channel index must be 1-500.");
        return Bc125Channel.Parse(SendRaw($"CIN,{index}"));
    }

    public void WriteChannel(Bc125Channel channel)
    {
        channel.Validate();
        var response = SendRaw($"CIN,{channel.ToCinFields()}");
        if (response != "CIN,OK")
            throw new Bc125ProtocolException($"Scanner rejected channel {channel.Index}: '{response}'.");
    }

    public void DeleteChannel(int index)
    {
        if (index is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(index), index, "Channel index must be 1-500.");
        var response = SendRaw($"DCH,{index}");
        if (response != "DCH,OK")
            throw new Bc125ProtocolException($"Failed to delete channel {index}: '{response}'.");
    }

    // ---- System settings (BLT/BSV/CLR/BPL/KBP) ----

    private static readonly Dictionary<Bc125BacklightEvent, string> BacklightCodes = new()
    {
        [Bc125BacklightEvent.AlwaysOn] = "AO",
        [Bc125BacklightEvent.AlwaysOff] = "AF",
        [Bc125BacklightEvent.KeyPress] = "KY",
        [Bc125BacklightEvent.Squelch] = "SQ",
        [Bc125BacklightEvent.KeyPlusSquelch] = "KS",
    };

    public Bc125BacklightEvent GetBacklight() =>
        BacklightCodes.Single(kv => kv.Value == SendRaw("BLT").Split(',')[1]).Key;

    public void SetBacklight(Bc125BacklightEvent value)
    {
        var response = SendRaw($"BLT,{BacklightCodes[value]}");
        if (response != "BLT,OK") throw new Bc125ProtocolException($"Failed to set backlight: '{response}'.");
    }

    /// <summary>Battery charge time in hours, 1-16.</summary>
    public int GetBatteryChargeTime() => int.Parse(SendRaw("BSV").Split(',')[1]);

    public void SetBatteryChargeTime(int hours)
    {
        var response = SendRaw($"BSV,{hours}");
        if (response != "BSV,OK") throw new Bc125ProtocolException($"Failed to set battery charge time: '{response}'.");
    }

    /// <summary>
    /// Resets all memory to factory defaults. The spec warns this "takes dozens of seconds" -
    /// the read timeout is raised for the duration of this call only.
    /// </summary>
    public void ClearAllMemory()
    {
        var original = _port.ReadTimeout;
        _port.ReadTimeout = 60_000;
        try
        {
            var response = SendRaw("CLR");
            if (response != "CLR,OK") throw new Bc125ProtocolException($"Clear All Memory failed: '{response}'.");
        }
        finally
        {
            _port.ReadTimeout = original;
        }
    }

    public Bc125BandPlan GetBandPlan() => (Bc125BandPlan)int.Parse(SendRaw("BPL").Split(',')[1]);

    /// <summary>Affects frequency step - issue before programming channel frequencies.</summary>
    public void SetBandPlan(Bc125BandPlan plan)
    {
        var response = SendRaw($"BPL,{(int)plan}");
        if (response != "BPL,OK") throw new Bc125ProtocolException($"Failed to set band plan: '{response}'.");
    }

    public Bc125KeyBeepSettings GetKeyBeep()
    {
        var fields = SendRaw("KBP").Split(',');
        return new Bc125KeyBeepSettings(int.Parse(fields[1]), fields[2] == "1");
    }

    public void SetKeyBeep(Bc125KeyBeepSettings settings)
    {
        var response = SendRaw($"KBP,{settings.Level},{(settings.KeyLocked ? 1 : 0)}");
        if (response != "KBP,OK") throw new Bc125ProtocolException($"Failed to set key beep: '{response}'.");
    }

    // ---- Scan settings (PRI/SCG) ----

    public Bc125PriorityMode GetPriorityMode() => (Bc125PriorityMode)int.Parse(SendRaw("PRI").Split(',')[1]);

    public void SetPriorityMode(Bc125PriorityMode mode)
    {
        var response = SendRaw($"PRI,{(int)mode}");
        if (response != "PRI,OK") throw new Bc125ProtocolException($"Failed to set priority mode: '{response}'.");
    }

    /// <summary>10 scan channel storage banks, index 0 = LCD icon "1" ... index 9 = LCD icon "0".</summary>
    public bool[] GetScanChannelGroupsEnabled() =>
        Bc125BitField.DecodeInvertedBitsAsEnabled(SendRaw("SCG").Split(',')[1]);

    public void SetScanChannelGroupsEnabled(bool[] enabled)
    {
        if (enabled.Length != 10) throw new ArgumentException("Expected 10 bank flags.", nameof(enabled));
        var response = SendRaw($"SCG,{Bc125BitField.EncodeEnabledAsInvertedBits(enabled)}");
        if (response != "SCG,OK") throw new Bc125ProtocolException($"Failed to set scan channel groups: '{response}'.");
    }

    // ---- Search / Close Call settings (SCO/GLF/ULF/LOF/CLC) ----

    public Bc125SearchCloseCallSettings GetSearchCloseCallSettings()
    {
        var fields = SendRaw("SCO").Split(',');
        return new Bc125SearchCloseCallSettings(int.Parse(fields[1]), fields[2] == "1");
    }

    public void SetSearchCloseCallSettings(Bc125SearchCloseCallSettings settings)
    {
        var response = SendRaw($"SCO,{settings.DelaySeconds},{(settings.CtcssDcsSearch ? 1 : 0)}");
        if (response != "SCO,OK") throw new Bc125ProtocolException($"Failed to set search/close call settings: '{response}'.");
    }

    /// <summary>Reads the full global lockout frequency list by repeatedly polling GLF until it returns -1.</summary>
    public IReadOnlyList<long> GetGlobalLockoutFrequencies()
    {
        var frequencies = new List<long>();
        while (true)
        {
            var value = SendRaw("GLF,").Split(',')[1];
            if (value == "-1") break;
            frequencies.Add(Bc125Frequency.FromField(value));
        }
        return frequencies;
    }

    /// <summary>Removes a frequency from the global lockout list.</summary>
    public void UnlockGlobalLockoutFrequency(long frequencyHz)
    {
        var response = SendRaw($"ULF,{Bc125Frequency.ToField(frequencyHz)}");
        if (response != "ULF,OK") throw new Bc125ProtocolException($"Failed to unlock frequency: '{response}'.");
    }

    /// <summary>Adds a frequency to the global lockout list.</summary>
    public void LockOutFrequency(long frequencyHz)
    {
        var response = SendRaw($"LOF,{Bc125Frequency.ToField(frequencyHz)}");
        if (response != "LOF,OK") throw new Bc125ProtocolException($"Failed to lock out frequency: '{response}'.");
    }

    public Bc125CloseCallSettings GetCloseCallSettings() => ParseCloseCallSettings(SendRaw("CLC"));

    public void SetCloseCallSettings(Bc125CloseCallSettings settings)
    {
        var band = Bc125BitField.EncodeOnAsBits(
            [settings.VhfLow, settings.CivilAir, settings.VhfHigh, settings.MilitaryAir, settings.Uhf]);
        // CLC's own LOUT is 0:Lockout/1:Unlocked - opposite polarity to CIN's LOUT. See Bc125CloseCallSettings doc.
        var response = SendRaw(
            $"CLC,{(int)settings.Mode},{(settings.AlertBeep ? 1 : 0)},{(settings.AlertLight ? 1 : 0)},{band},{(settings.UnlockedForScan ? 1 : 0)}");
        if (response != "CLC,OK") throw new Bc125ProtocolException($"Failed to set close call settings: '{response}'.");
    }

    private static Bc125CloseCallSettings ParseCloseCallSettings(string response)
    {
        var f = response.Split(',');
        var band = Bc125BitField.DecodeBitsAsOn(f[4]);
        return new Bc125CloseCallSettings(
            (Bc125CloseCallMode)int.Parse(f[1]), f[2] == "1", f[3] == "1",
            VhfLow: band[0], CivilAir: band[1], VhfHigh: band[2], MilitaryAir: band[3], Uhf: band[4],
            UnlockedForScan: f[5] == "1");
    }

    // ---- Service / Custom search settings (SSG/CSG/CSP) ----

    public Bc125ServiceSearchBanks GetServiceSearchBanks()
    {
        var bits = Bc125BitField.DecodeInvertedBitsAsEnabled(SendRaw("SSG").Split(',')[1]);
        return new Bc125ServiceSearchBanks(bits[0], bits[1], bits[2], bits[3], bits[4], bits[5], bits[6], bits[7], bits[8], bits[9]);
    }

    public void SetServiceSearchBanks(Bc125ServiceSearchBanks banks)
    {
        var bits = new[]
        {
            banks.Police, banks.FireEmergency, banks.HamRadio, banks.Marine, banks.Railroad,
            banks.CivilAir, banks.MilitaryAir, banks.CbRadio, banks.FrsGmrsMurs, banks.Racing,
        };
        var response = SendRaw($"SSG,{Bc125BitField.EncodeEnabledAsInvertedBits(bits)}");
        if (response != "SSG,OK") throw new Bc125ProtocolException($"Failed to set service search banks: '{response}'.");
    }

    /// <summary>10 custom search ranges, index 0 = LCD icon "1" ... index 9 = LCD icon "0".</summary>
    public bool[] GetCustomSearchGroupsEnabled() =>
        Bc125BitField.DecodeInvertedBitsAsEnabled(SendRaw("CSG").Split(',')[1]);

    public void SetCustomSearchGroupsEnabled(bool[] enabled)
    {
        if (enabled.Length != 10) throw new ArgumentException("Expected 10 range flags.", nameof(enabled));
        var response = SendRaw($"CSG,{Bc125BitField.EncodeEnabledAsInvertedBits(enabled)}");
        if (response != "CSG,OK") throw new Bc125ProtocolException($"Failed to set custom search groups: '{response}'.");
    }

    public Bc125CustomSearchRange GetCustomSearchRange(int index)
    {
        if (index is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(index), index, "Custom search index must be 1-10.");
        var f = SendRaw($"CSP,{index}").Split(',');
        return new Bc125CustomSearchRange(index, Bc125Frequency.FromField(f[2]), Bc125Frequency.FromField(f[3]));
    }

    public void SetCustomSearchRange(Bc125CustomSearchRange range)
    {
        var response = SendRaw(
            $"CSP,{range.Index},{Bc125Frequency.ToField(range.LowerLimitHz)},{Bc125Frequency.ToField(range.UpperLimitHz)}");
        if (response != "CSP,OK") throw new Bc125ProtocolException($"Failed to set custom search range {range.Index}: '{response}'.");
    }

    // ---- Weather / display / audio settings (WXS/CNT/VOL/SQL) ----

    public bool GetWeatherAlertPriority() => SendRaw("WXS").Split(',')[1] == "1";

    public void SetWeatherAlertPriority(bool enabled)
    {
        var response = SendRaw($"WXS,{(enabled ? 1 : 0)}");
        if (response != "WXS,OK") throw new Bc125ProtocolException($"Failed to set weather alert priority: '{response}'.");
    }

    /// <summary>LCD contrast, 1-15.</summary>
    public int GetLcdContrast() => int.Parse(SendRaw("CNT").Split(',')[1]);

    public void SetLcdContrast(int contrast)
    {
        var response = SendRaw($"CNT,{contrast}");
        if (response != "CNT,OK") throw new Bc125ProtocolException($"Failed to set LCD contrast: '{response}'.");
    }

    /// <summary>Volume level, 0-15. Not restricted to Program Mode.</summary>
    public int GetVolume() => int.Parse(SendRaw("VOL").Split(',')[1]);

    public void SetVolume(int level)
    {
        var response = SendRaw($"VOL,{level}");
        if (response != "VOL,OK") throw new Bc125ProtocolException($"Failed to set volume: '{response}'.");
    }

    /// <summary>Squelch level: 0=Open, 1-14, 15=Close. Not restricted to Program Mode.</summary>
    public int GetSquelch() => int.Parse(SendRaw("SQL").Split(',')[1]);

    public void SetSquelch(int level)
    {
        var response = SendRaw($"SQL,{level}");
        if (response != "SQL,OK") throw new Bc125ProtocolException($"Failed to set squelch: '{response}'.");
    }

    /// <summary>Sends one command and returns the single-line response with its trailing CR stripped.</summary>
    private string SendRaw(string command)
    {
        _port.DiscardInBuffer();
        _port.WriteLine(command);
        var response = _port.ReadLine();

        if (response == "ERR")
            throw new Bc125ProtocolException($"'{command}' was rejected as a format/value error (ERR).");
        if (response == "NG")
            throw new Bc125ProtocolException($"'{command}' is not valid right now (NG) - check Program Mode state.");

        return response;
    }

    private static string StripPrefix(string response, string prefix) =>
        response.StartsWith(prefix, StringComparison.Ordinal) ? response[prefix.Length..] : response;
}
