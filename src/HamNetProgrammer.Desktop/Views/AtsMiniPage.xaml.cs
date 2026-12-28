using HamNetProgrammer.Desktop.Utils;
using System.Globalization;
using System.IO.Ports;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using HamNetProgrammer.Core.Radios.AtsMini;

namespace HamNetProgrammer.Desktop.Views;

/// <summary>
/// Memory programming for the ATS-Mini SI4732 receiver running H.J. Berndt's firmware. The radio
/// has 64 memory slots and no names on them, so this page is a single list rather than
/// ScannerPage's library-and-radio pair.
///
/// Same "know what's really on the device" rule as ScannerPage: Write is only enabled after a Read,
/// sends only the slots that differ from that read, frees slots that were removed locally, and
/// refuses to write if the radio no longer matches the last read (someone stored a memory on the
/// radio itself in between) rather than overwrite it blind.
///
/// Each step holds the COM port only for the duration of that step - no long-lived connection,
/// since the radio's command spacing (see AtsMiniTransport) makes every exchange slow anyway and a
/// held port would just block other tools.
/// </summary>
public sealed partial class AtsMiniPage : Page
{
    private static readonly SolidColorBrush NotConnectedBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x5a, 0x65, 0x70));
    private static readonly SolidColorBrush ConnectedBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x4c, 0xaf, 0x50));
    private static readonly SolidColorBrush ErrorBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0xe9, 0x45, 0x60));
    private static readonly SolidColorBrush NeutralStatusBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0));
    private static readonly SolidColorBrush SuccessStatusBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x6b, 0xb0, 0xb8));

    private static readonly (string Label, AtsMiniMode Mode)[] ModeChoices =
    [
        ("AM", AtsMiniMode.Am),
        ("USB", AtsMiniMode.Usb),
        ("LSB", AtsMiniMode.Lsb),
        ("FM", AtsMiniMode.Fm),
    ];

    private readonly DispatcherQueue _uiQueue;
    private readonly SortedDictionary<int, AtsMiniMemory> _working = new();
    private Dictionary<int, AtsMiniMemory>? _radioSnapshot;
    private bool _operationInProgress;

    private readonly PortListWatcher _portWatcher;

    public AtsMiniPage()
    {
        this.InitializeComponent();
        this.NavigationCacheMode = Microsoft.UI.Xaml.Navigation.NavigationCacheMode.Enabled;
        RadioActivity.Changed += OnRadioActivityChanged; // the page is cached for the app's lifetime
        _uiQueue = DispatcherQueue.GetForCurrentThread();
        ModeComboBox.ItemsSource = ModeChoices.Select(c => c.Label).ToList();
        ModeComboBox.SelectedIndex = 0;
        _portWatcher = new PortListWatcher(this, PortComboBox, () => _operationInProgress, () => _radioSnapshot is not null);
        RefreshPorts();
        RefreshList();
    }

    // ---- Row model for the list ----

    private sealed class MemoryRow
    {
        public required int SlotNumber { get; init; }
        public AtsMiniMemory? Memory { get; init; }
        public string Slot => SlotNumber.ToString("00", CultureInfo.InvariantCulture);
        public string Frequency => Memory?.FrequencyDisplay ?? "-";
        public string Mode => Memory?.ModeDisplay ?? "";
        public string Band => Memory?.BandDisplay ?? "";
        public string Bfo => Memory is null || Memory.IsFm ? "" : Memory.Bfo.ToString(CultureInfo.InvariantCulture);
        public string Status { get; init; } = "";

        // ListView uses this as the item's accessible name (screen readers, UI Automation).
        public override string ToString() => $"M{Slot} {Frequency} {Mode} {Status}".TrimEnd();
    }

    private void RefreshList()
    {
        var rows = new List<MemoryRow>();
        var slots = _working.Keys.Union(_radioSnapshot?.Keys ?? Enumerable.Empty<int>()).OrderBy(s => s);
        foreach (var slot in slots)
        {
            _working.TryGetValue(slot, out var local);
            AtsMiniMemory? onRadio = null;
            _radioSnapshot?.TryGetValue(slot, out onRadio);

            string status;
            if (_radioSnapshot is null) status = "not read from radio";
            else if (local is null) status = "will be freed";
            else if (onRadio is null) status = "new";
            else if (onRadio != local) status = "changed";
            else status = "";

            rows.Add(new MemoryRow { SlotNumber = slot, Memory = local ?? onRadio, Status = status });
        }
        MemoryListView.ItemsSource = rows;
        UpdateButtonStates();
    }

    private (List<AtsMiniMemory> ToWrite, List<int> ToFree) PendingChanges()
    {
        if (_radioSnapshot is null) return ([], []);
        var toWrite = _working.Values.Where(m => !_radioSnapshot.TryGetValue(m.Slot, out var r) || r != m).ToList();
        var toFree = _radioSnapshot.Keys.Where(s => !_working.ContainsKey(s)).OrderBy(s => s).ToList();
        return (toWrite, toFree);
    }

    // ---- Ports / state ----

    private void OnRefreshPortsClicked(object sender, RoutedEventArgs e) => RefreshPorts();

    private void RefreshPorts() => _portWatcher.Refresh(FindEsp32S3Ports().FirstOrDefault());

    /// <summary>
    /// COM port names Windows has assigned to the ESP32-S3's native USB-Serial/JTAG interface
    /// (VID 303A, PID 1001), which is what the ATS-Mini shows up as. Machines with a pile of
    /// virtual COM ports otherwise default to COM1. Not proof it's an ATS-Mini - any ESP32-S3
    /// board shares that ID - the status check on Read is what confirms it.
    /// </summary>
    private static List<string> FindEsp32S3Ports()
    {
        var result = new List<string>();
        try
        {
            using var usb = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB");
            if (usb is null) return result;
            foreach (var deviceId in usb.GetSubKeyNames().Where(n => n.StartsWith("VID_303A&PID_1001", StringComparison.OrdinalIgnoreCase)))
            {
                using var device = usb.OpenSubKey(deviceId);
                if (device is null) continue;
                foreach (var instance in device.GetSubKeyNames())
                {
                    using var parameters = device.OpenSubKey($@"{instance}\Device Parameters");
                    if (parameters?.GetValue("PortName") is string portName)
                        result.Add(portName);
                }
            }
        }
        catch (System.Security.SecurityException) { }
        catch (UnauthorizedAccessException) { }
        return result;
    }

    private string? SelectedPort => PortComboBox.SelectedItem as string;

    private void UpdateButtonStates()
    {
        _uiQueue.TryEnqueue(() =>
        {
            var idle = !_operationInProgress;
            var (toWrite, toFree) = PendingChanges();
            var free = idle && !RadioActivity.IsOther(RadioName);
            ReadButton.IsEnabled = free;
            RefreshPortsButton.IsEnabled = idle;
            OpenFileButton.IsEnabled = idle;
            SaveFileButton.IsEnabled = idle && _working.Count > 0;
            ApplyButton.IsEnabled = idle;
            NextFreeButton.IsEnabled = idle;
            RemoveButton.IsEnabled = idle && MemoryListView.SelectedItems.Count > 0;
            WriteButton.IsEnabled = free && _radioSnapshot is not null && (toWrite.Count > 0 || toFree.Count > 0);
            WriteButton.Content = _radioSnapshot is null
                ? "Write Changes to Radio"
                : $"Write Changes to Radio ({toWrite.Count} set, {toFree.Count} freed)";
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

    private const string RadioName = "ATS-Mini";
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

    private void SetStatusText(string status) =>
        _uiQueue.TryEnqueue(() => OperationStatusText.Text = status);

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

    /// <summary>Mirrors the other radio pages: the shell's copy of the connection indicator is what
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

    // ---- Read ----

    private async void OnReadClicked(object sender, RoutedEventArgs e)
    {
        if (_operationInProgress) return;
        var port = SelectedPort;
        if (port is null)
        {
            SetComplete(false, "Select the radio's COM port first.");
            return;
        }

        if (_radioSnapshot is not null && PendingChanges() is var (w, f) && w.Count + f.Count > 0)
        {
            var confirm = new ContentDialog
            {
                Title = "Discard unsaved changes?",
                Content = $"You have {w.Count + f.Count} change(s) not yet written to the radio. Reading replaces the list with what's on the radio.",
                PrimaryButtonText = "Read Anyway",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = this.XamlRoot,
            };
            if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
        }

        SetBusy(true, "Checking the radio...");
        Log($"Opening {port}...");

        var result = await Task.Run(() =>
        {
            try
            {
                using var radio = new AtsMiniTransport(port);
                radio.Open();
                var status = radio.GetStatus();
                Log($"Radio on {status.FrequencyDisplay} {status.ModeName}, battery {status.BatteryVolts} V.");
                SetStatusText("Reading memories (the radio needs a few seconds between commands)...");
                var memories = radio.ReadMemories();
                return (Memories: memories, Status: status, Error: (string?)null);
            }
            catch (Exception ex)
            {
                return (Memories: (List<AtsMiniMemory>?)null, Status: (AtsMiniStatus?)null, Error: ex.Message);
            }
        });

        SetBusy(false);
        if (result.Error is not null || result.Memories is null)
        {
            Log($"Error: {result.Error}");
            SetComplete(false, result.Error ?? "Read failed.");
            SetConnectionStatus(false, "ATS-Mini not read.");
            return;
        }

        _radioSnapshot = result.Memories.ToDictionary(m => m.Slot);
        _working.Clear();
        foreach (var m in result.Memories) _working[m.Slot] = m;
        RefreshList();
        Log($"Read {result.Memories.Count} memory slot(s) in use.");
        SetComplete(true, $"Read {result.Memories.Count} memory slot(s).");
        SetConnectionStatus(true, $"ATS-Mini on {port}.");
    }

    // ---- Write ----

    private async void OnWriteClicked(object sender, RoutedEventArgs e)
    {
        if (_operationInProgress || _radioSnapshot is null) return;
        var port = SelectedPort;
        if (port is null)
        {
            SetComplete(false, "Select the radio's COM port first.");
            return;
        }

        var (toWrite, toFree) = PendingChanges();
        if (toWrite.Count == 0 && toFree.Count == 0) return;

        var confirm = new ContentDialog
        {
            Title = "Write Changes to Radio",
            Content = $"This sets {toWrite.Count} slot(s) and frees {toFree.Count} slot(s) on the radio. " +
                      "Other slots are left as they are. The radio is read first to make sure it still matches " +
                      "the last read, and read again afterwards to verify. Continue?",
            PrimaryButtonText = "Write",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = this.XamlRoot,
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        var expected = _working.Values.ToList();
        var snapshot = _radioSnapshot;
        SetBusy(true, "Checking the radio still matches the last read...");
        Log($"Writing {toWrite.Count} slot(s), freeing {toFree.Count}...");

        var result = await Task.Run(() =>
        {
            try
            {
                using var radio = new AtsMiniTransport(port);
                radio.Open();
                radio.GetStatus();

                var current = radio.ReadMemories();
                if (current.Count != snapshot.Count || current.Any(m => !snapshot.TryGetValue(m.Slot, out var s) || s != m))
                    return (Success: false, Message: "The radio's memories changed since the last read (a memory stored on the radio itself?). Read again, then redo your edits.", ReadBack: current);

                SetStatusText("Uploading...");
                radio.WriteMemories(toWrite, toFree, (done, total) => SetProgress(done, total, "Uploading..."));

                SetBusy(true, "Reading back to verify...");
                var readBack = radio.ReadMemories();
                var mismatched = expected.Where(m => !readBack.Contains(m)).Select(m => m.Slot)
                    .Concat(readBack.Where(m => !expected.Contains(m)).Select(m => m.Slot))
                    .Distinct().OrderBy(s => s).ToList();
                if (mismatched.Count > 0)
                {
                    Log($"Verify mismatch on slot(s): {string.Join(", ", mismatched)}");
                    return (Success: false, Message: $"Verify failed on {mismatched.Count} slot(s) - list now shows what the radio really has.", ReadBack: readBack);
                }
                return (Success: true, Message: $"{toWrite.Count} set, {toFree.Count} freed, all {readBack.Count} slots verified.", ReadBack: readBack);
            }
            catch (Exception ex)
            {
                return (Success: false, Message: ex.Message, ReadBack: (List<AtsMiniMemory>?)null);
            }
        });

        SetBusy(false);
        if (result.ReadBack is not null)
        {
            // Whatever happened, the snapshot is now the radio's real content. On success this
            // equals the working list; on failure the user sees exactly which slots differ.
            _radioSnapshot = result.ReadBack.ToDictionary(m => m.Slot);
            if (result.Success)
            {
                _working.Clear();
                foreach (var m in result.ReadBack) _working[m.Slot] = m;
            }
            RefreshList();
        }
        Log(result.Success ? $"Write complete: {result.Message}" : $"Error: {result.Message}");
        SetComplete(result.Success, result.Message);
    }

    // ---- Editing ----

    private void OnMemorySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateButtonStates();
        if (MemoryListView.SelectedItems.Count != 1 || MemoryListView.SelectedItem is not MemoryRow row) return;
        var memory = _working.TryGetValue(row.SlotNumber, out var local) ? local : row.Memory;
        if (memory is null) return;

        SlotBox.Value = memory.Slot;
        ModeComboBox.SelectedIndex = Array.FindIndex(ModeChoices, c => c.Mode == memory.Mode);
        FrequencyBox.Text = memory.IsFm
            ? (memory.Frequency / 100.0).ToString("0.00", CultureInfo.InvariantCulture)
            : memory.Frequency.ToString(CultureInfo.InvariantCulture);
        BfoBox.Value = memory.Bfo;
        EditErrorText.Text = "";
    }

    private void OnModeChanged(object sender, SelectionChangedEventArgs e)
    {
        var isFm = SelectedMode == AtsMiniMode.Fm;
        FrequencyBox.Header = isFm ? "Frequency (MHz)" : "Frequency (kHz)";
        BfoBox.IsEnabled = SelectedMode is AtsMiniMode.Usb or AtsMiniMode.Lsb;
    }

    private AtsMiniMode SelectedMode =>
        ModeComboBox.SelectedIndex >= 0 ? ModeChoices[ModeComboBox.SelectedIndex].Mode : AtsMiniMode.Am;

    private void OnApplyClicked(object sender, RoutedEventArgs e)
    {
        EditErrorText.Text = "";
        try
        {
            if (double.IsNaN(SlotBox.Value)) throw new FormatException("Enter a slot number.");
            var slot = (int)SlotBox.Value;
            var mode = SelectedMode;
            if (!double.TryParse(FrequencyBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var freq))
                throw new FormatException("Enter a frequency.");

            AtsMiniMemory memory;
            if (mode == AtsMiniMode.Fm)
            {
                memory = AtsMiniMemory.ForFmMhz(slot, freq);
            }
            else
            {
                var bfo = mode is AtsMiniMode.Usb or AtsMiniMode.Lsb && !double.IsNaN(BfoBox.Value) ? (int)BfoBox.Value : 0;
                memory = AtsMiniMemory.ForKhz(slot, (int)Math.Round(freq), mode, bfo);
                // Only VHF/LW/ALL band numbers are confirmed, so new memories always go in ALL. A
                // memory read from the radio keeps its own band only while its frequency is
                // unchanged (e.g. just a BFO tweak) - a new frequency might fall outside that band.
                if (_working.TryGetValue(slot, out var existing) && !existing.IsFm && existing.Frequency == memory.Frequency)
                    memory = memory with { Band = existing.Band };
            }
            memory.Validate();

            if (_working.TryGetValue(slot, out var replaced))
                Log($"M{slot:00}: {replaced.FrequencyDisplay} {replaced.ModeDisplay} -> {memory.FrequencyDisplay} {memory.ModeDisplay}");
            _working[slot] = memory;
            RefreshList();
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            EditErrorText.Text = ex.Message;
        }
    }

    private void OnNextFreeClicked(object sender, RoutedEventArgs e)
    {
        var free = Enumerable.Range(AtsMiniMemory.MinSlot, AtsMiniMemory.MaxSlot).FirstOrDefault(s => !_working.ContainsKey(s));
        if (free == 0)
        {
            EditErrorText.Text = "All 64 slots are in use.";
            return;
        }
        MemoryListView.SelectedItems.Clear();
        SlotBox.Value = free;
        FrequencyBox.Text = "";
        EditErrorText.Text = "";
    }

    private void OnRemoveClicked(object sender, RoutedEventArgs e)
    {
        var slots = MemoryListView.SelectedItems.OfType<MemoryRow>().Select(r => r.SlotNumber).ToList();
        foreach (var slot in slots) _working.Remove(slot);
        if (slots.Count > 0) Log($"Removed slot(s) {string.Join(", ", slots.Select(s => s.ToString("00", CultureInfo.InvariantCulture)))} (not yet written).");
        RefreshList();
    }

    // ---- Files ----

    private async void OnOpenFileClicked(object sender, RoutedEventArgs e)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        picker.FileTypeFilter.Add(".txt");
        picker.FileTypeFilter.Add("*");
        picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary;
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;

        var (memories, warnings) = AtsMiniMemory.ParseFile(await File.ReadAllLinesAsync(file.Path));
        foreach (var w in warnings) Log($"  Warning: {w}");
        var invalid = new List<string>();
        _working.Clear();
        foreach (var m in memories)
        {
            try
            {
                m.Validate();
                _working[m.Slot] = m;
            }
            catch (ArgumentException ex)
            {
                invalid.Add($"M{m.SlotDisplay}: {ex.Message}");
            }
        }
        foreach (var i in invalid) Log($"  Skipped {i}");
        Log($"Opened {file.Path}: {_working.Count} memory slot(s).");
        RefreshList();
    }

    private async void OnSaveFileClicked(object sender, RoutedEventArgs e)
    {
        var picker = new Windows.Storage.Pickers.FileSavePicker();
        picker.FileTypeChoices.Add("ATS-Mini memory file", [".txt"]);
        picker.SuggestedFileName = "ats-mini-memories";
        picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary;
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;

        await File.WriteAllLinesAsync(file.Path, AtsMiniMemory.ToFileLines(_working.Values));
        Log($"Saved {_working.Count} memory slot(s) to {file.Path}.");
    }
}
