using System.Diagnostics;
using System.IO.Ports;
using System.Text;

namespace HamNetProgrammer.Core.Radios.AtsMini;

public sealed class AtsMiniProtocolException(string message) : Exception(message);

/// <summary>Parsed reply to the '?' status command, e.g. "400,8880,0,FM ,FM ,5,50,5,0,4.31".
/// Only the fields this app relies on are named; the rest are kept raw.</summary>
public sealed record AtsMiniStatus(string Raw, int Frequency, string BandName, string ModeName, string BatteryVolts)
{
    public string FrequencyDisplay => ModeName.Trim() == "FM"
        ? $"{Frequency / 100.0:0.00} MHz"
        : $"{Frequency} kHz";
}

/// <summary>
/// Serial (USB CDC) protocol of H.J. Berndt's ATS-Mini firmware (hjberndt.de/dvb), confirmed on
/// an ATS-Mini V4 running his Oct 1 2026 build:
/// - "?" returns one status line
/// - "4" exports the memory list: a "9999" header line, then one <see cref="AtsMiniMemory"/> line
///   per used slot
/// - sending "9999" followed by memory lines imports them; the radio answers "Receiving
///   Memories..." then "Done.". Only the slots sent are touched (selective overwrite), and a slot
///   written with frequency 9999 is freed
///
/// Two traps found the hard way:
/// - The ESP32-S3's native USB-Serial/JTAG resets the chip when DTR/RTS toggle on open, which
///   reboots the radio. DTR and RTS are held low before the port is opened.
/// - HJB's page asks for at least 1 ms between characters when uploading; a bulk write can drop
///   characters, so <see cref="WriteMemories"/> paces each byte.
/// - A command sent less than about 6 s after the previous one is silently dropped (measured:
///   a 5 s gap fails every time, 6 s works every time). Every send here waits out
///   <see cref="MinCommandSpacing"/> first, so a read-status-then-export sequence takes a while.
///
/// Replies are not framed or acknowledged per command, and the radio may also emit unsolicited
/// status output, so every read here filters for the lines it expects rather than assuming the
/// next line is the answer.
/// </summary>
public sealed class AtsMiniTransport : IDisposable
{
    /// <summary>Measured lower bound is between 5 and 6 s; a little margin on top.</summary>
    public static readonly TimeSpan MinCommandSpacing = TimeSpan.FromSeconds(6.5);

    private readonly SerialPort _port;
    private readonly Stopwatch _sinceLastCommand = new();

    public AtsMiniTransport(string portName)
    {
        _port = new SerialPort(portName, 115200, Parity.None, 8, StopBits.One)
        {
            DtrEnable = false,
            RtsEnable = false,
            Handshake = Handshake.None,
            ReadTimeout = 200,
            WriteTimeout = 2000,
            Encoding = Encoding.Latin1,
        };
    }

    public bool IsOpen => _port.IsOpen;

    public void Open()
    {
        _port.Open();
        _port.DtrEnable = false;
        _port.RtsEnable = false;
    }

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

    /// <summary>Sends "?" and returns the parsed status line. Also serves as the firmware check:
    /// stock esp32-si4732 firmware doesn't answer "?" in this 10-field format.</summary>
    public AtsMiniStatus GetStatus()
    {
        SendCommand("?");
        var lines = ReadLinesUntilQuiet(TimeSpan.FromSeconds(6), TimeSpan.FromMilliseconds(600));
        foreach (var line in lines)
        {
            var f = line.Split(',');
            if (f.Length == 10 && int.TryParse(f[1], out var freq))
                return new AtsMiniStatus(line, freq, f[3].Trim(), f[4].Trim(), f[9].Trim());
        }
        throw new AtsMiniProtocolException(lines.Count == 0
            ? "No reply to the status command. Is this an ATS-Mini running H.J. Berndt's firmware?"
            : $"Unrecognised status reply: '{string.Join(" / ", lines)}'. Only H.J. Berndt's firmware is supported.");
    }

    /// <summary>Exports all used memory slots ("4" command).</summary>
    public List<AtsMiniMemory> ReadMemories()
    {
        SendCommand("4");
        var lines = ReadLinesUntilQuiet(TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(1500));
        var header = lines.FindIndex(l => l == "9999");
        if (header < 0)
            throw new AtsMiniProtocolException(lines.Count == 0
                ? "No reply to the memory export command."
                : $"Memory export had no '9999' header: '{string.Join(" / ", lines.Take(5))}'.");
        return lines.Skip(header + 1)
            .Select(AtsMiniMemory.TryParse)
            .OfType<AtsMiniMemory>()
            .OrderBy(m => m.Slot)
            .ToList();
    }

    /// <summary>Uploads the given memories and frees the given slots (frequency 9999) in one
    /// upload. Only these slots change on the radio; everything else is left as it was. Does not
    /// verify - call <see cref="ReadMemories"/> afterwards for that.</summary>
    public void WriteMemories(IReadOnlyCollection<AtsMiniMemory> memories, IReadOnlyCollection<int>? freeSlots = null,
        Action<int, int>? progress = null)
    {
        freeSlots ??= [];
        if (memories.Count == 0 && freeSlots.Count == 0) return;
        foreach (var m in memories) m.Validate();
        foreach (var s in freeSlots)
            if (s is < AtsMiniMemory.MinSlot or > AtsMiniMemory.MaxSlot)
                throw new ArgumentOutOfRangeException(nameof(freeSlots), s, "Slot must be 1-64.");
        if (memories.Any(m => freeSlots.Contains(m.Slot)))
            throw new ArgumentException("A slot can't be both written and freed in the same upload.", nameof(freeSlots));

        var lines = memories.Select(m => m.ToLine())
            .Concat(freeSlots.Select(s => $"{s:00},{AtsMiniMemory.FreeSlotFrequency:00000},{AtsMiniBands.All},{(int)AtsMiniMode.Am},0"));
        WriteRaw(lines, progress);
    }

    private void WriteRaw(IEnumerable<string> memoryLines, Action<int, int>? progress)
    {
        var payload = Encoding.ASCII.GetBytes("9999\n" + string.Join("\n", memoryLines) + "\n");
        WaitForCommandSpacing();
        Drain();
        _sinceLastCommand.Restart();
        for (var i = 0; i < payload.Length; i++)
        {
            _port.BaseStream.Write(payload, i, 1);
            _port.BaseStream.Flush();
            Thread.Sleep(2);
            progress?.Invoke(i + 1, payload.Length);
        }

        // "Done." only comes once the radio decides the upload has ended (an input pause of a
        // couple of seconds), so the quiet window must not end the wait early.
        var lines = ReadLinesUntilQuiet(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15), stopWhen: l => l == "Done.");
        if (!lines.Contains("Done."))
            throw new AtsMiniProtocolException(lines.Count == 0
                ? "The radio didn't acknowledge the memory upload."
                : $"The radio didn't confirm the memory upload: '{string.Join(" / ", lines)}'.");
    }

    private void SendCommand(string command)
    {
        WaitForCommandSpacing();
        Drain();
        _port.Write(command);
        _sinceLastCommand.Restart();
    }

    private void WaitForCommandSpacing()
    {
        if (!_sinceLastCommand.IsRunning) return;
        var remaining = MinCommandSpacing - _sinceLastCommand.Elapsed;
        if (remaining > TimeSpan.Zero) Thread.Sleep(remaining);
    }

    private void Drain()
    {
        Thread.Sleep(100);
        _port.DiscardInBuffer();
    }

    /// <summary>Collects lines until nothing has arrived for <paramref name="quiet"/>, the
    /// <paramref name="stopWhen"/> line arrives, or <paramref name="total"/> elapses.</summary>
    private List<string> ReadLinesUntilQuiet(TimeSpan total, TimeSpan quiet, Func<string, bool>? stopWhen = null)
    {
        var lines = new List<string>();
        var buffer = new StringBuilder();
        var overall = Stopwatch.StartNew();
        var sinceData = Stopwatch.StartNew();
        var sawAny = false;

        while (overall.Elapsed < total)
        {
            var chunk = _port.BytesToRead > 0 ? _port.ReadExisting() : "";
            if (chunk.Length > 0)
            {
                sawAny = true;
                sinceData.Restart();
                buffer.Append(chunk);
                var text = buffer.ToString();
                var lastNewline = text.LastIndexOf('\n');
                if (lastNewline >= 0)
                {
                    foreach (var line in text[..lastNewline].Split('\n'))
                    {
                        var trimmed = line.Trim('\r', ' ', '\t');
                        if (trimmed.Length == 0) continue;
                        lines.Add(trimmed);
                        if (stopWhen?.Invoke(trimmed) == true) return lines;
                    }
                    buffer.Clear().Append(text[(lastNewline + 1)..]);
                }
            }
            else
            {
                if (sawAny && sinceData.Elapsed >= quiet) break;
                Thread.Sleep(20);
            }
        }

        var tail = buffer.ToString().Trim('\r', '\n', ' ', '\t');
        if (tail.Length > 0) lines.Add(tail);
        return lines;
    }
}
