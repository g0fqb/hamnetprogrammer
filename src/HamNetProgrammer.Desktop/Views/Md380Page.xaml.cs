using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using HamNetProgrammer.Core.Data;
using HamNetProgrammer.Core.Radios.TyT;
using HamNetProgrammer.Desktop.Utils;

namespace HamNetProgrammer.Desktop.Views;

/// <summary>
/// Read-only MD-380/MD-390 codeplug import - the DFU-based counterpart of RadioPage's "Read
/// Codeplug" for the AnyTone D878UV, but much narrower in scope: no write/backup/restore, since
/// this session never built or verified a write path for this radio family (see
/// TytMd380CodeplugImporter's remarks on why write is a separately-scoped effort).
///
/// Doesn't reuse RadioPage's port picker - the MD-380 only exposes this interface in DFU/
/// bootloader mode over USB (see TytDfuTransport's remarks), there's no COM port to select.
/// </summary>
public sealed partial class Md380Page : Page
{
    private static readonly SolidColorBrush NotConnectedBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x5a, 0x65, 0x70));
    private static readonly SolidColorBrush ConnectedBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x4c, 0xaf, 0x50));
    private static readonly SolidColorBrush ErrorBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0xe9, 0x45, 0x60));
    private static readonly SolidColorBrush NeutralStatusBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0));
    private static readonly SolidColorBrush SuccessStatusBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x6b, 0xb0, 0xb8));

    // The only two Identify() strings this app's memory map/codecs are confirmed against - see
    // TytMd380MemoryMap's remarks ("the MD-380 and MD-390 share this identical layout"). Refusing
    // everything else (MD-UV380/MD-UV390/2017/DM-1701 etc.) mirrors RadioPage's
    // RadioRiskTier.Validated gate on Read Codeplug: decoding an unconfirmed layout fails
    // invisibly - wrong data imported into the shared database - rather than loudly.
    private static readonly string[] SupportedDeviceIds = ["DR780", "MD390"];

    private readonly DispatcherQueue _uiQueue;
    private bool _operationInProgress;
    private bool _deviceDetected;

    public Md380Page()
    {
        this.InitializeComponent();
        this.NavigationCacheMode = Microsoft.UI.Xaml.Navigation.NavigationCacheMode.Enabled;
        RadioActivity.Changed += OnRadioActivityChanged; // the page is cached for the app's lifetime
        _uiQueue = DispatcherQueue.GetForCurrentThread();
        RefreshDeviceStatus();
    }

    private void OnRefreshClicked(object sender, RoutedEventArgs e) => RefreshDeviceStatus();

    private void RefreshDeviceStatus()
    {
        // Only a USB presence check (VID/PID match, which several unrelated devices share - see
        // TytDfuTransport's remarks) - this never confirms it's actually a TyT radio, and never
        // will on its own. Identify() only happens when "Read Codeplug from Radio" is clicked -
        // this status line used to imply Detect itself should progress to "identified", which it
        // deliberately never does, so the wording below says that plainly instead.
        _deviceDetected = TytDfuTransport.AnyDeviceConnected();
        UpdateButtonStates();
        SetConnectionStatus(_deviceDetected,
            _deviceDetected ? "USB device present - click \"Read Codeplug\" to identify it." : "No DFU device detected.");
    }

    private void UpdateButtonStates()
    {
        _uiQueue.TryEnqueue(() =>
        {
            var enabled = !_operationInProgress && !RadioActivity.IsOther(RadioName);
            RefreshButton.IsEnabled = enabled;
            ReadCodeplugButton.IsEnabled = enabled && _deviceDetected;
        });
    }

    private void Log(string message)
    {
        _uiQueue.TryEnqueue(() =>
        {
            LogText.Text += (LogText.Text.Length > 0 ? "\n" : "") + message;
            LogScrollViewer.ChangeView(null, LogScrollViewer.ScrollableHeight, null);
        });
    }

    private const string RadioName = "MD-380";
    private bool _waitingForOther;

    private void OnRadioActivityChanged()
    {
        UpdateButtonStates();
        var waiting = RadioActivity.IsOther(RadioName);
        if (waiting == _waitingForOther) return;
        _waitingForOther = waiting;
        var text = waiting ? RadioActivity.WaitingText : "";
        _uiQueue.TryEnqueue(() =>
        {
            OperationStatusText.Text = text;
            OperationStatusText.Foreground = NeutralStatusBrush;
        });
    }

    private void SetBusy(bool busy, string status = "")
    {
        RadioActivity.Set(RadioName, busy);
        _operationInProgress = busy;
        UpdateButtonStates();
        _uiQueue.TryEnqueue(() =>
        {
            if (busy)
            {
                OperationProgressBar.IsIndeterminate = true;
                OperationStatusText.Text = status;
                OperationStatusText.Foreground = NeutralStatusBrush;
            }
        });
    }

    private void SetProgress(long current, long total, string status)
    {
        _uiQueue.TryEnqueue(() =>
        {
            OperationProgressBar.IsIndeterminate = false;
            OperationProgressBar.Maximum = Math.Max(total, 1);
            OperationProgressBar.Value = Math.Min(current, OperationProgressBar.Maximum);
            OperationStatusText.Text = status;
            OperationStatusText.Foreground = NeutralStatusBrush;
        });
    }

    private void SetComplete(bool success, string message)
    {
        _uiQueue.TryEnqueue(() =>
        {
            OperationProgressBar.IsIndeterminate = false;
            OperationProgressBar.Value = OperationProgressBar.Maximum;
            OperationStatusText.Text = (success ? "Done - " : "Failed - ") + message;
            OperationStatusText.Foreground = success ? SuccessStatusBrush : ErrorBrush;
        });
    }

    /// <summary>Mirrors RadioPage/ScannerPage: the shell's copy of the connection indicator is what
    /// persists after navigating away.</summary>
    private void SetConnectionStatus(bool connected, string text)
    {
        _uiQueue.TryEnqueue(() =>
        {
            ConnectionDot.Fill = connected ? ConnectedBrush : NotConnectedBrush;
            ConnectionStatusText.Text = text;
        });
        AppShell.ActiveInstance?.SetConnectionStatus(RadioName, connected, text);
    }

    private async void OnReadCodeplugClicked(object sender, RoutedEventArgs e)
    {
        if (_operationInProgress) return;

        SetBusy(true, "Identifying radio...");
        Log("Opening DFU device to identify the radio...");

        // Single TytDfuTransport session spans identify all the way through to Reboot() at the
        // very end - deliberately never closed and reopened mid-flow. The first version of this
        // method opened a separate session just to identify, closed it, then opened a second fresh
        // session for the actual read - which crashed with a native access violation (0xc0000005 in
        // coreclr.dll, confirmed via Windows' own WER crash record, 2026-07-28) partway through the
        // read loop. The CLI's RunTytDump - known to work, it produced the real dump this whole
        // codec/importer layer was verified against - never closes and reopens either; it does
        // identify-then-read in one continuous session. Matching that exactly, rather than the
        // two-session pattern RadioPage/ScannerPage use for their COM-port radios (fine there -
        // COM ports don't have this native USB context lifecycle issue).
        TytDfuTransport radio;
        string deviceId;
        try
        {
            (radio, deviceId) = await Task.Run(() =>
            {
                var r = new TytDfuTransport();
                try
                {
                    r.Open();
                    r.EnterProgramMode();
                    var id = r.Identify();
                    return (r, id);
                }
                catch
                {
                    r.Dispose();
                    throw;
                }
            });
        }
        catch (Exception ex)
        {
            Log($"Error identifying device: {ex.Message}");
            SetComplete(false, $"Could not identify device: {ex.Message}");
            SetBusy(false);
            RefreshDeviceStatus();
            return;
        }

        Log($"Device identifier: '{deviceId}'");
        SetBusy(false);

        if (!SupportedDeviceIds.Contains(deviceId))
        {
            radio.Dispose();
            Log($"Read Codeplug refused: '{deviceId}' isn't a hardware-verified model for this import (only MD-380/MD-390 are).");
            SetComplete(false, $"'{deviceId}' isn't supported - decoding it could silently import wrong data. Only MD-380/MD-390 are hardware-verified.");
            SetConnectionStatus(true, $"{deviceId} detected (unsupported for import).");
            return;
        }

        SetConnectionStatus(true, $"{deviceId} detected.");

        var confirm = new ContentDialog
        {
            Title = "Read Codeplug from Radio",
            Content = "This reads the radio (read-only, nothing is erased or written), then updates this database: " +
                      "new zones/channels/contacts/lists get added, and anything that already matches by name " +
                      "gets its details and membership refreshed to match the radio. Nothing already in the " +
                      "database is deleted. The radio will reboot out of DFU mode when this finishes. Continue?",
            PrimaryButtonText = "Read",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = this.XamlRoot,
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary)
        {
            Log("Read Codeplug cancelled.");
            radio.Dispose(); // device stays in DFU mode, harmless - user can just retry
            return;
        }

        SetBusy(true, "Reading radio memory...");
        Log("Reading the radio (same DFU session as identify)...");

        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var dumpPath = Path.Combine(AppPaths.DumpsDirectory, $"tyt_{stamp}.bin");

        var result = await Task.Run(() =>
        {
            try
            {
                using var _ = radio; // dispose at the very end now, not before this point
                const uint start = TytMd380MemoryMap.DumpStartAddress;
                const uint end = TytMd380MemoryMap.ImageSize;
                const int chunkSize = 1024;

                using (var output = new FileStream(dumpPath, FileMode.Create, FileAccess.Write))
                {
                    var buffer = new byte[chunkSize];
                    for (var address = start; address < end; address += chunkSize)
                    {
                        radio.Read(address, buffer, chunkSize);
                        output.Write(buffer, 0, chunkSize);
                        SetProgress(address - start, end - start, $"Reading... 0x{address:x6}");
                    }
                }

                Log("Rebooting radio back to normal mode...");
                radio.Reboot();
                Log($"Read complete. Saved to {dumpPath}");

                Log("Decoding and importing into the database...");
                var dump = TytMd380DumpReader.Load(dumpPath);
                using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
                var importResult = TytMd380CodeplugImporter.Import(db, dump);

                foreach (var category in importResult.Categories)
                {
                    Log($"  {category.Category}: {category.Matched} matched, {category.New} new, {category.Skipped} skipped.");
                    foreach (var label in category.NewItemLabels)
                        Log($"    + {label}");
                }
                foreach (var warning in importResult.Warnings)
                    Log($"  Warning: {warning}");

                return (Success: true, Message: $"Read complete - {importResult.Categories.Sum(c => c.New)} new, {importResult.Categories.Sum(c => c.Matched)} matched.");
            }
            catch (Exception ex)
            {
                Log($"Error: {ex.Message}");
                return (Success: false, Message: ex.Message);
            }
        });

        SetBusy(false);
        SetComplete(result.Success, result.Message);
        RefreshDeviceStatus();
    }
}
