using System.IO.Ports;
using Microsoft.Win32;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>
/// Finds an AnyTone from what Windows knows about its USB port, without sending the radio anything.
/// Asking the radio itself what it is means putting it in programming mode, and leaving that restarts it.
///
/// USB only gives the make of its USB chip, which other equipment can share, so the model is remembered
/// from the last time a radio was really asked. That is only good enough to show what's connected:
/// RadioPage.OpenRadioAsync still asks the radio before anything is read or written.
/// </summary>
public static class AnyToneUsb
{
    private const string UsbId = "VID_28E9&PID_018A";

    /// <summary>Ports that are present now and belong to the USB chip AnyTone radios use.</summary>
    public static List<string> FindPorts()
    {
        var present = SerialPort.GetPortNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var found = new List<string>();
        try
        {
            using var device = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\USB\{UsbId}");
            foreach (var instance in device?.GetSubKeyNames() ?? [])
            {
                using var parameters = device!.OpenSubKey($@"{instance}\Device Parameters");
                if (parameters?.GetValue("PortName") is string port && present.Contains(port) && !found.Contains(port)) found.Add(port);
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // Not being able to look only means the radio gets asked instead.
        }
        return found;
    }

    /// <summary>The model last confirmed by a radio, or null if none has been.</summary>
    public static string? RememberedDeviceId
    {
        get
        {
            try
            {
                return File.Exists(AppPaths.KnownAnyTonePath) && File.ReadAllText(AppPaths.KnownAnyTonePath).Trim() is { Length: > 0 } id ? id : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
        set
        {
            try
            {
                if (value is null) File.Delete(AppPaths.KnownAnyTonePath);
                else File.WriteAllText(AppPaths.KnownAnyTonePath, value);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Costs one extra restart next time.
            }
        }
    }
}
