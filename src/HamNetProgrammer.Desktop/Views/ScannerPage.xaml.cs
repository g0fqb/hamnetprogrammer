using System.IO.Ports;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using HamNetProgrammer.Core.Import;
using HamNetProgrammer.Core.Radios.Uniden;
using HamNetProgrammer.Desktop.Utils;

namespace HamNetProgrammer.Desktop.Views;

public sealed partial class ScannerPage : Page
{
    private static readonly SolidColorBrush NotConnectedBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x5a, 0x65, 0x70));
    private static readonly SolidColorBrush ConnectedBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x4c, 0xaf, 0x50));
    private static readonly SolidColorBrush ErrorBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0xe9, 0x45, 0x60));
    private static readonly SolidColorBrush NeutralStatusBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0));
    private static readonly SolidColorBrush SuccessStatusBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x6b, 0xb0, 0xb8));
    private static readonly SolidColorBrush OnRadioBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0));
    private static readonly SolidColorBrush NewStatusBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x4c, 0xaf, 0x50));
    private static readonly SolidColorBrush NormalNameBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0xdc, 0xe6, 0xea));
    private static readonly SolidColorBrush EmptySlotBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x4a, 0x55, 0x60));

    private sealed record ChannelPreviewRow(int Index, string Name, string FrequencyMHz, string Modulation, string Status, SolidColorBrush StatusColor, SolidColorBrush NameColor);
    private sealed record LibraryResultRow(long Id, string Name, long FrequencyHz, Bc125Modulation Modulation, string FrequencyMHz, bool Mine, string Group, string Notes, bool Heard)
    {
        public string GroupText => Group.Length > 0 ? $"  {Group}" : "";
        public string HeardText => Heard ? "  Heard" : "";
        public string Details => string.Join("\n", new[] { Name, Group, Notes }.Where(t => t.Length > 0));
    }

    private readonly DispatcherQueue _uiQueue;
    private readonly Microsoft.Data.Sqlite.SqliteConnection _libraryDb;
    private bool _operationInProgress;
    private bool _connected;
    private Bc125Transport? _radio;
    private string? _connectedPort;
    private List<Bc125Channel> _importedChannels = [];
    // Indices confirmed present on the physical scanner as of the last Read from Scanner (or the
    // last successful Write, which updates this to match) - NOT the same as _importedChannels'
    // indices. The difference between the two is exactly what Write needs to reconcile: anything in
    // this set but no longer in _importedChannels was removed locally and must be explicitly
    // DCH-deleted on the radio, not just left alone - a scanner slot never clears itself just
    // because your local list moved on.
    private HashSet<int> _deviceSnapshotIndices = [];

    // The Radio panel as last read from or written to the scanner, to tell whether it holds unsent changes.
    private List<Bc125Channel> _lastSynced = [];

    private readonly PortListWatcher _portWatcher;

    public ScannerPage()
    {
        this.InitializeComponent();
        // Same reasoning as RadioPage: without this, navigating away and back rebuilds the page,
        // silently dropping the imported/staged channel list, library connection, and any open
        // radio connection.
        this.NavigationCacheMode = Microsoft.UI.Xaml.Navigation.NavigationCacheMode.Enabled;
        RadioActivity.Changed += OnRadioActivityChanged; // the page is cached for the app's lifetime
        _uiQueue = DispatcherQueue.GetForCurrentThread();
        _libraryDb = Bc125LibraryDatabase.OpenOrCreate(AppPaths.Bc125LibraryDbPath);
        _portWatcher = new PortListWatcher(this, PortComboBox, () => _operationInProgress, () => _connected);
        RefreshPorts();
        UpdateButtonStates();
        RunLibrarySearch(); // shows the whole library by default - no need to search first to browse it
        RefreshBankPresets();
    }

    private void OnRefreshClicked(object sender, RoutedEventArgs e) => RefreshPorts();

    private void RefreshPorts() => _portWatcher.Refresh();

    private void OnPortSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_connected) return;
        // Switching ports while connected invalidates the open session - close it rather than
        // leaving a stale Bc125Transport pointed at a port that's no longer selected.
        DisconnectRadio();
        SetConnectionStatus(false, "Not connected.");
    }

    private string? SelectedPort => PortComboBox.SelectedItem as string;

    private void Log(string message)
    {
        _uiQueue.TryEnqueue(() =>
        {
            LogText.Text += (LogText.Text.Length > 0 ? "\n" : "") + message;
            LogScrollViewer.ChangeView(null, LogScrollViewer.ScrollableHeight, null);
        });
    }

    private void UpdateButtonStates()
    {
        _uiQueue.TryEnqueue(() =>
        {
            var enabled = !_operationInProgress;
            var pendingDeletes = _deviceSnapshotIndices.Except(_importedChannels.Select(c => c.Index)).Any();
            var free = enabled && !RadioActivity.IsOther(RadioName);
            ConnectButton.IsEnabled = free && !_connected;
            DisconnectButton.IsEnabled = free && _connected;
            SettingsButton.IsEnabled = free && _connected;
            RefreshButton.IsEnabled = enabled;
            ImportToLibraryButton.IsEnabled = enabled;
            LibrarySearchButton.IsEnabled = enabled;
            AddMineButton.IsEnabled = PasteMineButton.IsEnabled = EditMineButton.IsEnabled = DeleteMineButton.IsEnabled = HeardButton.IsEnabled = SuggestButton.IsEnabled = SetGroupButton.IsEnabled = RemoveListButton.IsEnabled = OfcomButton.IsEnabled = enabled;
            AddSelectedToBankButton.IsEnabled = enabled;
            MoveSelectedButton.IsEnabled = enabled;
            RemoveSelectedButton.IsEnabled = enabled;
            LoadPresetButton.IsEnabled = enabled;
            SaveBankAsPresetButton.IsEnabled = enabled;
            DeletePresetButton.IsEnabled = enabled;
            WriteButton.IsEnabled = free && _connected && (_importedChannels.Count > 0 || pendingDeletes);
        });
    }

    private const string RadioName = "scanner";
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

    /// <summary>Mirrors RadioPage: shell's copy of the connection indicator is what persists after
    /// navigating away, since which radio (of possibly several) is connected is meaningful app-wide.</summary>
    private void SetConnectionStatus(bool connected, string text)
    {
        _connected = connected;
        UpdateButtonStates();
        _uiQueue.TryEnqueue(() =>
        {
            ConnectionDot.Fill = connected ? ConnectedBrush : NotConnectedBrush;
            ConnectionStatusText.Text = text;
        });
        AppShell.ActiveInstance?.SetConnectionStatus(RadioName, connected, text);
    }

    private async void OnConnectClicked(object sender, RoutedEventArgs e)
    {
        var port = SelectedPort;
        if (port is null)
        {
            Log("No port selected.");
            return;
        }

        SetBusy(true, $"Connecting to {port}...");
        Log($"Opening {port}...");
        try
        {
            var (model, firmware) = await Task.Run(() =>
            {
                var radio = new Bc125Transport(port);
                radio.Open();
                radio.EnterProgramMode();
                var m = radio.GetModel();
                var fw = radio.GetFirmwareVersion();
                _radio = radio;
                return (m, fw);
            });

            _connectedPort = port;
            Log($"Connected: {model} ({firmware}) on {port}. Scanner is now in Program Mode.");
            SetConnectionStatus(true, $"Connected: {model} on {port}");
            SetComplete(true, $"Connected to {model} on {port}.");

            if (!_importedChannels.OrderBy(c => c.Index).SequenceEqual(_lastSynced.OrderBy(c => c.Index)) && !await ConfirmReplaceUnsentAsync())
                Log("Kept your unsent list. The scanner's own channels were not loaded.");
            else
                await ReadFromScannerAsync(_radio!);
        }
        catch (Exception ex)
        {
            Log($"ERROR connecting: {ex.Message}");
            // Also after a failed read: writing over a scanner whose channels were never seen could lose them.
            await Task.Run(DisconnectRadio);
            SetConnectionStatus(false, "Not connected.");
            SetComplete(false, ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnDisconnectClicked(object sender, RoutedEventArgs e)
    {
        SetBusy(true, "Disconnecting...");
        await Task.Run(DisconnectRadio);
        Log("Disconnected. Scanner has returned to normal operation.");
        SetConnectionStatus(false, "Not connected.");
        SetComplete(true, "Disconnected.");
        SetBusy(false);
    }

    /// <summary>Best-effort exit back to Scan Hold mode before closing - if the radio has already
    /// gone away (unplugged) this still tears down the local port handle rather than leaving it open.</summary>
    private void DisconnectRadio()
    {
        if (_radio is null) return;
        try { _radio.ExitProgramMode(); } catch { }
        _radio.Dispose();
        _radio = null;
        _connectedPort = null;
    }

    private async void OnSettingsClicked(object sender, RoutedEventArgs e)
    {
        if (_radio is null) return;
        try
        {
            await Bc125SettingsDialog.ShowAsync(this.XamlRoot, _radio, Log);
        }
        catch (Exception ex)
        {
            Log($"ERROR in settings: {ex.Message}");
        }
    }

    private async Task<bool> ConfirmReplaceUnsentAsync() => await new ContentDialog
    {
        Title = "Load the scanner's channels?",
        Content = new TextBlock
        {
            Text = "The Radio list has changes you haven't written to the scanner. Loading replaces them.\n\nIf you keep your list, writing it replaces whatever is in the same channel numbers on the scanner.",
            TextWrapping = TextWrapping.Wrap,
        },
        PrimaryButtonText = "Load from Scanner",
        CloseButtonText = "Keep My List",
        DefaultButton = ContentDialogButton.Close,
        XamlRoot = this.XamlRoot,
    }.ShowAsync() == ContentDialogResult.Primary;

    /// <summary>Fills the Radio panel with what is on the scanner. Runs as part of connecting, which handles any error.</summary>
    private async Task ReadFromScannerAsync(Bc125Transport radio)
    {
        SetBusy(true, "Reading channels from scanner...");
        Log("Reading all 500 channel slots (empty ones are skipped)...");
        var read = await Task.Run(() =>
        {
            var list = new List<Bc125Channel>();
            for (var i = 1; i <= 500; i++)
            {
                var channel = radio.ReadChannel(i);
                if (!channel.IsEmpty) list.Add(channel);
                if (i % 25 == 0 || i == 500) SetProgress(i, 500, $"Reading channel {i}/500 ({list.Count} programmed so far)");
            }
            return list;
        });

        _importedChannels = read;
        _deviceSnapshotIndices = read.Select(c => c.Index).ToHashSet();
        _lastSynced = [.. read];
        RefreshPreviewList();

        Log($"Read {read.Count} programmed channel(s) from the scanner, across {read.Select(c => Bc125Banks.GetBankNumber(c.Index)).Distinct().Count()} bank(s).");
        SetComplete(true, $"Read {read.Count} channel(s) from the scanner.");
    }

    private async void OnImportToLibraryClicked(object sender, RoutedEventArgs e)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        picker.FileTypeFilter.Add(".csv");
        picker.FileTypeFilter.Add(".xlsx");
        // Not read, but shown: a download saved in another format would otherwise just seem to be missing.
        foreach (var other in new[] { ".xls", ".xml", ".txt" }) picker.FileTypeFilter.Add(other);
        picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder;
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        if (file.FileType.ToLowerInvariant() is not (".csv" or ".xlsx"))
        {
            await ExplainAsync("Choose the CSV or Excel export", $"{file.Name} is a {file.FileType.TrimStart('.')} file, which this page can't read. On the UKAFG page press Export again and choose CSV File or Excel File, under General.");
            return;
        }

        Log($"Importing {file.Path} into the local library...");
        try
        {
            var (inserted, duplicates, warnings) = await Task.Run(() => Bc125LibraryDatabase.ImportCsv(_libraryDb, file.Path));
            foreach (var w in warnings) Log($"  {w}");
            Log($"Library import: {inserted} new, {duplicates} already present.");
            RunLibrarySearch(); // refresh the browse view (or the current filter, if one's set) with the new data
        }
        catch (Exception ex)
        {
            Log($"ERROR importing to library: {ex.Message}");
            await ExplainAsync("That file wasn't imported", ex.Message);
        }
    }

    private void OnLibrarySearchClicked(object sender, RoutedEventArgs e) => RunLibrarySearch();

    /// <summary>
    /// Runs whatever's currently in the name search box - blank means no filter, so with it blank
    /// this returns the WHOLE library. Called on page load, after every library import, and on an
    /// explicit Search click, so the panel always shows something browsable rather than starting
    /// empty and looking broken until you type a query.
    /// </summary>
    private void RunLibrarySearch()
    {
        var nameFilter = LibrarySearchNameBox.Text;

        try
        {
            var results = Bc125LibraryDatabase.Search(_libraryDb, nameFilter, null, null, mineOnly: MineOnlyCheckBox.IsChecked == true);
            var total = Bc125LibraryDatabase.Count(_libraryDb);
            LibraryResultsListView.ItemsSource = results
                .Select(r => new LibraryResultRow(r.Id, r.Name, r.FrequencyHz, r.Modulation, (r.FrequencyHz / 1_000_000.0).ToString("0.000000"), r.Mine, r.Group, r.Notes, r.Heard))
                .ToList();
            LibraryResultCountText.Text = results.Count == total
                ? $"showing all {total}"
                : $"showing {results.Count} of {total}";
        }
        catch (Exception ex)
        {
            Log($"ERROR searching library: {ex.Message}");
        }
    }

    // ---- My frequencies ----

    private void OnMineOnlyClicked(object sender, RoutedEventArgs e) => RunLibrarySearch();

    private async void OnAddMineClicked(object sender, RoutedEventArgs e)
    {
        var added = await MyFrequencyDialog.ShowEditAsync(this.XamlRoot, null);
        if (added is not null) SaveMine([added]);
    }

    private async void OnPasteMineClicked(object sender, RoutedEventArgs e)
    {
        var pasted = await MyFrequencyDialog.ShowPasteAsync(this.XamlRoot);
        if (pasted is { Count: > 0 }) SaveMine(pasted);
    }

    private void SaveMine(IReadOnlyList<MyFrequency> frequencies)
    {
        try
        {
            var ids = Bc125LibraryDatabase.AddMine(_libraryDb, frequencies).ToHashSet();
            ShowMine(ids);
            Log($"Saved {ids.Count} to My Frequencies. They are ticked in the library: pick a bank and press Add to Radio to use them.");
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            Log($"ERROR saving to My Frequencies: {ex.Message}");
        }
    }

    // Shows the user's own frequencies with these ones ticked, ready to add to a bank.
    private void ShowMine(HashSet<long> ids)
    {
        MineOnlyCheckBox.IsChecked = true;
        LibrarySearchNameBox.Text = "";
        RunLibrarySearch();
        foreach (var row in LibraryResultsListView.Items.OfType<LibraryResultRow>().Where(r => ids.Contains(r.Id)).ToList())
            LibraryResultsListView.SelectedItems.Add(row);
    }

    private async void OnEditMineClicked(object sender, RoutedEventArgs e)
    {
        var selected = LibraryResultsListView.SelectedItems.Cast<LibraryResultRow>().ToList();
        if (selected.Count != 1)
        {
            await ExplainAsync("Edit a frequency", "Tick just the one you want to edit, then press Edit.");
            return;
        }
        var row = selected[0];
        if (!row.Mine)
        {
            await ExplainAsync("Not one of yours", $"{row.Name} came from an imported list, so it can't be edited. To keep your own version, press Add a Frequency.");
            return;
        }
        var edited = await MyFrequencyDialog.ShowEditAsync(this.XamlRoot, new MyFrequency(row.Name, row.FrequencyHz, row.Modulation, row.Group, row.Notes));
        if (edited is null) return;
        try
        {
            if (!Bc125LibraryDatabase.UpdateMine(_libraryDb, row.Id, edited))
            {
                await ExplainAsync("Already in the library", $"There is already a {edited.Name} on that frequency, so nothing was changed.");
                return;
            }
            RunLibrarySearch();
            Log($"Changed {edited.Name}. If it is already on the scanner, add it to a bank again to update it there.");
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            Log($"ERROR changing the frequency: {ex.Message}");
        }
    }

    private async void OnDeleteMineClicked(object sender, RoutedEventArgs e)
    {
        var mine = LibraryResultsListView.SelectedItems.Cast<LibraryResultRow>().Where(r => r.Mine).ToList();
        if (mine.Count == 0)
        {
            await ExplainAsync("Delete frequencies", "Tick one or more of your own frequencies first. Ones from an imported list can't be deleted here.");
            return;
        }
        var confirm = new ContentDialog
        {
            Title = mine.Count == 1 ? $"Delete {mine[0].Name}?" : $"Delete {mine.Count} of your frequencies?",
            Content = "They go from the library only. Anything already on the scanner stays there.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = this.XamlRoot,
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            Bc125LibraryDatabase.DeleteMine(_libraryDb, mine.Select(r => r.Id));
            RunLibrarySearch();
            Log($"Deleted {mine.Count} from My Frequencies.");
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            Log($"ERROR deleting: {ex.Message}");
        }
    }

    private async void OnHeardClicked(object sender, RoutedEventArgs e)
    {
        var selected = LibraryResultsListView.SelectedItems.Cast<LibraryResultRow>().ToList();
        if (selected.Count == 0)
        {
            await ExplainAsync("Mark as heard", "Tick the ones you've heard, then press Heard. Suggest for Me always keeps them.");
            return;
        }
        var heard = selected.Any(r => !r.Heard); // only unmarks when every ticked row is marked already
        try
        {
            Bc125LibraryDatabase.SetHeard(_libraryDb, selected.Select(r => r.Id), heard);
            RunLibrarySearch();
            Log(heard ? $"Marked {selected.Count} as heard." : $"{selected.Count} no longer marked as heard.");
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            Log($"ERROR marking as heard: {ex.Message}");
        }
    }

    private async void OnSetGroupClicked(object sender, RoutedEventArgs e)
    {
        var selected = LibraryResultsListView.SelectedItems.Cast<LibraryResultRow>().ToList();
        if (selected.Count == 0)
        {
            await ExplainAsync("Set a group", "Tick the ones you want first. To tick many at once, search for them and press Select All.");
            return;
        }
        try
        {
            var existing = Bc125LibraryDatabase.Search(_libraryDb, null, null, null).Select(c => c.Group).Where(g => g.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(g => g, StringComparer.OrdinalIgnoreCase).ToList();
            if (await LibraryListsDialog.ShowSetGroupAsync(this.XamlRoot, selected.Count, existing) is not { } group) return;
            Bc125LibraryDatabase.SetGroup(_libraryDb, selected.Select(r => r.Id), group);
            RunLibrarySearch();
            Log(group.Length > 0 ? $"Put {selected.Count} in the group {group}." : $"Took {selected.Count} out of their group.");
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            Log($"ERROR setting the group: {ex.Message}");
        }
    }

    private async void OnOfcomClicked(object sender, RoutedEventArgs e)
    {
        if (await OfcomDialog.ShowAsync(this.XamlRoot) is not { } found) return;
        try
        {
            Bc125LibraryDatabase.ReplaceOfcom(_libraryDb, found);
            RunLibrarySearch();
            Log($"Found {found.Count} local business frequencies, the nearest {found[0].Miles:0.#} miles away. Suggest for Me now uses them. Source: Ofcom.");
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            Log($"ERROR saving the local business list: {ex.Message}");
        }
    }

    private async void OnRemoveListClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var lists = Bc125LibraryDatabase.ListLists(_libraryDb);
            if (lists.Count == 0)
            {
                await ExplainAsync("Remove a List", "The library is empty.");
                return;
            }
            if (await LibraryListsDialog.ShowRemoveAsync(this.XamlRoot, lists) is not { } list) return;
            var removed = Bc125LibraryDatabase.RemoveList(_libraryDb, list);
            RunLibrarySearch();
            Log($"Removed {list.Name} from the library ({removed} frequencies).");
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            Log($"ERROR removing the list: {ex.Message}");
        }
    }

    private async void OnSuggestClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var library = Bc125LibraryDatabase.Search(_libraryDb, null, null, null);
            if (await SuggestChannelsDialog.ShowAsync(this.XamlRoot, library, _importedChannels, _connected) is not { } suggested) return;
            var last = Bc125Banks.GetChannelRange(suggested.Banks).Last;
            _importedChannels = [.. suggested.Channels, .. _importedChannels.Where(c => c.Index > last)];
            RefreshPreviewList();
            Log($"Put {suggested.Channels.Count} suggested channels in the Radio list. Change anything you like, then press Write to Scanner.");
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            Log($"ERROR making suggestions: {ex.Message}");
        }
    }

    private async Task ExplainAsync(string title, string text) => await new ContentDialog
    {
        Title = title,
        Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
        CloseButtonText = "OK",
        XamlRoot = this.XamlRoot,
    }.ShowAsync();

    private void OnLibrarySelectAllClicked(object sender, RoutedEventArgs e) => LibraryResultsListView.SelectAll();

    private void OnLibraryClearSelectionClicked(object sender, RoutedEventArgs e) => LibraryResultsListView.SelectedItems.Clear();

    // Skips "-- empty --" placeholder rows (from the bank gap view) - there's no underlying channel
    // to move/remove for those, so selecting them would just be visual noise.
    private void OnPreviewSelectAllClicked(object sender, RoutedEventArgs e)
    {
        PreviewListView.SelectedItems.Clear();
        if (PreviewListView.ItemsSource is IEnumerable<ChannelPreviewRow> rows)
            foreach (var row in rows.Where(r => r.Status != "empty"))
                PreviewListView.SelectedItems.Add(row);
    }

    private void OnPreviewClearSelectionClicked(object sender, RoutedEventArgs e) => PreviewListView.SelectedItems.Clear();

    private void OnAddSelectedToBankClicked(object sender, RoutedEventArgs e)
    {
        var selected = LibraryResultsListView.SelectedItems.Cast<LibraryResultRow>().ToList();
        if (selected.Count == 0)
        {
            Log("No library results selected.");
            return;
        }

        // Never overwrites an occupied slot (GetFreeIndicesInBank only ever returns genuinely free
        // ones) - and never duplicates, either: skip anything whose Name+Frequency already exists
        // ANYWHERE in the radio panel, so clicking Add twice with the same library selection is a
        // safe no-op on the second click instead of creating a second copy in the next free slots.
        var alreadyStaged = _importedChannels.Select(c => (c.Name, c.FrequencyHz)).ToHashSet();
        var toAdd = selected.Where(r => !alreadyStaged.Contains((r.Name, r.FrequencyHz))).ToList();
        var skippedDuplicates = selected.Count - toAdd.Count;

        var bank = (int)LibraryTargetBankBox.Value;
        var freeIndices = GetFreeIndicesInBank(bank, [], toAdd.Count);
        if (freeIndices.Count < toAdd.Count)
            Log($"Only {freeIndices.Count} free slot(s) in bank {bank} - {toAdd.Count - freeIndices.Count} item(s) not added (existing slots were never overwritten).");

        for (var i = 0; i < freeIndices.Count; i++)
        {
            var row = toAdd[i];
            _importedChannels.Add(new Bc125Channel
            {
                Index = freeIndices[i],
                Name = row.Name,
                FrequencyHz = row.FrequencyHz,
                Modulation = row.Modulation,
                ToneCode = Bc125ToneCodes.None,
                DelaySeconds = 2,
                LockedOut = false,
                Priority = false,
            });
        }
        RefreshPreviewList();
        Log($"Added {Math.Min(freeIndices.Count, toAdd.Count)} channel(s) to bank {bank}." +
            (skippedDuplicates > 0 ? $" {skippedDuplicates} already staged, skipped." : ""));
    }

    private void OnMoveSelectedClicked(object sender, RoutedEventArgs e)
    {
        var selectedRows = PreviewListView.SelectedItems.Cast<ChannelPreviewRow>().ToList();
        if (selectedRows.Count == 0)
        {
            Log("No radio-panel channels selected.");
            return;
        }

        var selectedIndices = selectedRows.Select(r => r.Index).ToHashSet();
        var selectedChannels = _importedChannels.Where(c => selectedIndices.Contains(c.Index)).ToList();
        var bank = (int)MoveTargetBankBox.Value;

        // Excludes the selected channels themselves from the "already used" check - their current
        // slots are about to be freed by this move, so they shouldn't block themselves.
        var freeIndices = GetFreeIndicesInBank(bank, selectedChannels, selectedChannels.Count);
        if (freeIndices.Count < selectedChannels.Count)
            Log($"Only {freeIndices.Count} free slot(s) in bank {bank} - {selectedChannels.Count - freeIndices.Count} channel(s) left where they were.");

        _importedChannels.RemoveAll(c => selectedIndices.Contains(c.Index));
        for (var i = 0; i < freeIndices.Count; i++)
            _importedChannels.Add(selectedChannels[i] with { Index = freeIndices[i] });
        for (var i = freeIndices.Count; i < selectedChannels.Count; i++)
            _importedChannels.Add(selectedChannels[i]); // no room - put back unchanged rather than dropping

        RefreshPreviewList();
        Log($"Moved {Math.Min(freeIndices.Count, selectedChannels.Count)} channel(s) to bank {bank}.");
    }

    private void OnRemoveSelectedClicked(object sender, RoutedEventArgs e)
    {
        var selectedRows = PreviewListView.SelectedItems.Cast<ChannelPreviewRow>().ToList();
        if (selectedRows.Count == 0)
        {
            Log("No radio-panel channels selected.");
            return;
        }

        var selectedIndices = selectedRows.Select(r => r.Index).ToHashSet();
        var removed = _importedChannels.RemoveAll(c => selectedIndices.Contains(c.Index));
        RefreshPreviewList();

        var wereOnRadio = selectedIndices.Count(i => _deviceSnapshotIndices.Contains(i));
        Log(wereOnRadio > 0
            ? $"Removed {removed} channel(s) from the radio panel. {wereOnRadio} of those were actually on the scanner and will be cleared (DCH) on the next Write."
            : $"Removed {removed} channel(s) from the radio panel (not yet written, so nothing on the scanner is affected).");
    }

    private void RefreshBankPresets()
    {
        var presets = Bc125LibraryDatabase.ListBankPresets(_libraryDb);
        BankPresetComboBox.ItemsSource = presets;
    }

    private void OnSaveBankAsPresetClicked(object sender, RoutedEventArgs e) => _ = SaveBankAsPresetAsync();

    private async Task SaveBankAsPresetAsync()
    {
        var bank = (int)LibraryTargetBankBox.Value;
        var (first, last) = Bc125Banks.GetChannelRange(bank);
        var channelsInBank = _importedChannels.Where(c => c.Index >= first && c.Index <= last).ToList();
        if (channelsInBank.Count == 0)
        {
            Log($"Bank {bank} is empty in the radio panel - nothing to save as a preset.");
            return;
        }

        var name = await TextInputDialog.ShowAsync(this.XamlRoot, "Save Bank as Preset",
            "Preset name (e.g. 'Coningsby')", "");
        if (string.IsNullOrWhiteSpace(name)) return;

        Bc125LibraryDatabase.SaveBankPreset(_libraryDb, name.Trim(), first, channelsInBank);
        RefreshBankPresets();
        Log($"Saved bank {bank} ({channelsInBank.Count} channel(s)) as preset '{name.Trim()}'.");
    }

    private void OnLoadPresetClicked(object sender, RoutedEventArgs e)
    {
        if (BankPresetComboBox.SelectedItem is not Bc125BankPreset preset)
        {
            Log("No preset selected.");
            return;
        }

        var bank = (int)LibraryTargetBankBox.Value;
        var (first, last) = Bc125Banks.GetChannelRange(bank);
        var loaded = Bc125LibraryDatabase.LoadBankPreset(_libraryDb, preset.Id, first);

        // Loading a preset means "this bank should now look exactly like the preset" - clear
        // whatever's currently staged there first (same non-destructive-to-device semantics as
        // Remove; an actual DCH only happens on Write, and only for slots that were really on the
        // radio).
        var existingInBank = _importedChannels.Count(c => c.Index >= first && c.Index <= last);
        _importedChannels.RemoveAll(c => c.Index >= first && c.Index <= last);
        _importedChannels.AddRange(loaded);
        RefreshPreviewList();

        Log($"Loaded preset '{preset.Name}' ({loaded.Count} channel(s)) into bank {bank}" +
            (existingInBank > 0 ? $", replacing {existingInBank} channel(s) that were there." : "."));
    }

    private void OnDeletePresetClicked(object sender, RoutedEventArgs e)
    {
        if (BankPresetComboBox.SelectedItem is not Bc125BankPreset preset)
        {
            Log("No preset selected.");
            return;
        }

        Bc125LibraryDatabase.DeleteBankPreset(_libraryDb, preset.Id);
        RefreshBankPresets();
        Log($"Deleted preset '{preset.Name}'.");
    }

    /// <summary>The next <paramref name="count"/> channel slots in <paramref name="bank"/> that
    /// aren't already occupied by a staged channel - excluding <paramref name="excluding"/> (used by
    /// Move to let a channel's own current slot count as free for the move).</summary>
    private List<int> GetFreeIndicesInBank(int bank, IReadOnlyCollection<Bc125Channel> excluding, int count)
    {
        var (first, last) = Bc125Banks.GetChannelRange(bank);
        var excludingIndices = excluding.Select(c => c.Index).ToHashSet();
        var used = _importedChannels.Where(c => !excludingIndices.Contains(c.Index)).Select(c => c.Index).ToHashSet();
        return Enumerable.Range(first, last - first + 1).Where(i => !used.Contains(i)).Take(count).ToList();
    }

    private void RefreshPreviewList()
    {
        _importedChannels = _importedChannels.OrderBy(c => c.Index).ToList();
        ApplyPreviewFilter();

        var pendingDeletes = _deviceSnapshotIndices.Except(_importedChannels.Select(c => c.Index)).Count();
        var bankCount = _importedChannels.Select(c => Bc125Banks.GetBankNumber(c.Index)).Distinct().Count();
        ImportSummaryText.Text = _importedChannels.Count == 0 && pendingDeletes == 0
            ? "Press Connect (left) and the channels on your scanner appear here."
            : $"{_importedChannels.Count} channel(s) across {bankCount} bank(s)." +
              (pendingDeletes > 0 ? $" {pendingDeletes} slot(s) will be cleared on the scanner when you Write." : "");
        UpdateButtonStates();
    }

    private void OnPreviewSearchChanged(object sender, TextChangedEventArgs e) => ApplyPreviewFilter();

    private void OnPreviewBankFilterChanged(NumberBox sender, NumberBoxValueChangedEventArgs args) => ApplyPreviewFilter();

    private ChannelPreviewRow BuildRow(Bc125Channel ch)
    {
        var onRadio = _lastSynced.Contains(ch); // the same channel, not just something in that slot
        return new ChannelPreviewRow(ch.Index, ch.Name, (ch.FrequencyHz / 1_000_000.0).ToString("0.000000"), ch.Modulation.ToString(),
            onRadio ? "on radio" : "new", onRadio ? OnRadioBrush : NewStatusBrush, NormalNameBrush);
    }

    private static ChannelPreviewRow BuildEmptyRow(int index) =>
        new(index, "— empty —", "", "", "empty", EmptySlotBrush, EmptySlotBrush);

    /// <summary>
    /// Typing a name filter always just lists matches - no point showing empty-slot placeholders
    /// alongside a text search. With no name filter, the default (not just when a bank is explicitly
    /// picked) is to show the FULL 50-slot layout, including empty "-- empty --" rows, for every
    /// bank that's currently "in play" - has a staged channel, or has a pending delete left over
    /// from the last Read (so fully clearing a bank via Remove doesn't make it disappear from view
    /// before the delete is actually written). This is what makes a gap from Remove show up
    /// immediately without any extra step - the earlier version only did this once you'd manually
    /// typed a bank number into View Bank, which is exactly what looked like the list "closing up".
    /// The View Bank box, when set, just narrows this down to one bank instead of every active one.
    /// </summary>
    private void ApplyPreviewFilter()
    {
        var nameFilter = PreviewSearchBox.Text;
        var explicitBank = double.IsNaN(PreviewBankFilterBox.Value) ? (int?)null : (int)PreviewBankFilterBox.Value;

        if (!string.IsNullOrWhiteSpace(nameFilter))
        {
            var matches = _importedChannels.Where(c =>
                c.Name.Contains(nameFilter, StringComparison.OrdinalIgnoreCase) &&
                (explicitBank is null || Bc125Banks.GetBankNumber(c.Index) == explicitBank));
            PreviewListView.ItemsSource = matches.Select(BuildRow).ToList();
            return;
        }

        var activeBanks = _importedChannels.Select(c => c.Index)
            .Concat(_deviceSnapshotIndices)
            .Select(Bc125Banks.GetBankNumber)
            .Distinct()
            .Where(b => explicitBank is null || b == explicitBank)
            .OrderBy(b => b);

        var byIndex = _importedChannels.ToDictionary(c => c.Index);
        var rows = new List<ChannelPreviewRow>();
        foreach (var bank in activeBanks)
        {
            var (first, last) = Bc125Banks.GetChannelRange(bank);
            for (var i = first; i <= last; i++)
                rows.Add(byIndex.TryGetValue(i, out var ch) ? BuildRow(ch) : BuildEmptyRow(i));
        }
        PreviewListView.ItemsSource = rows;
    }

    private async void OnWriteClicked(object sender, RoutedEventArgs e)
    {
        if (_radio is null) return;

        var channels = _importedChannels;
        var toDelete = _deviceSnapshotIndices.Except(channels.Select(c => c.Index)).OrderBy(i => i).ToList();
        if (channels.Count == 0 && toDelete.Count == 0) return;

        var radio = _radio;
        var totalOps = toDelete.Count + channels.Count * 2;
        SetBusy(true, $"Syncing to scanner: {channels.Count} channel(s), {toDelete.Count} to clear...");
        Log($"Syncing to {_connectedPort}: writing {channels.Count} channel(s), clearing {toDelete.Count} removed slot(s)...");

        try
        {
            var mismatches = 0;
            var readback = new List<Bc125Channel>();
            var op = 0;
            await Task.Run(() =>
            {
                foreach (var index in toDelete)
                {
                    radio.DeleteChannel(index);
                    op++;
                    SetProgress(op, totalOps, $"Cleared #{index}");
                }

                for (var i = 0; i < channels.Count; i++)
                {
                    var channel = channels[i];
                    radio.WriteChannel(channel);
                    op++;
                    SetProgress(op, totalOps, $"Wrote #{channel.Index} ({i + 1}/{channels.Count})");
                }

                for (var i = 0; i < channels.Count; i++)
                {
                    var expected = channels[i];
                    var actual = radio.ReadChannel(expected.Index);
                    readback.Add(actual);
                    if (!actual.IsReadbackOf(expected))
                    {
                        mismatches++;
                        Log($"  MISMATCH #{expected.Index}: wrote '{expected.Name}' {expected.FrequencyHz / 1_000_000.0:0.000000}MHz {expected.Modulation}, " +
                            $"read '{actual.Name}' {actual.FrequencyHz / 1_000_000.0:0.000000}MHz {actual.Modulation}");
                    }
                    op++;
                    SetProgress(op, totalOps, $"Verified #{expected.Index} ({i + 1}/{channels.Count})");
                }
            });

            // The radio now matches _importedChannels exactly (writes verified, deletes sent) - this
            // becomes the new baseline so a subsequent edit/write cycle diffs against reality again.
            // Show what the scanner actually holds, including the mode it chose for Auto.
            _importedChannels = readback.Where(c => !c.IsEmpty).ToList();
            _deviceSnapshotIndices = _importedChannels.Select(c => c.Index).ToHashSet();
            _lastSynced = [.. _importedChannels];
            RefreshPreviewList();

            if (mismatches == 0)
            {
                Log($"Synced: {channels.Count} channel(s) written and verified, {toDelete.Count} slot(s) cleared.");
                SetComplete(true, $"{channels.Count} written, {toDelete.Count} cleared.");
            }
            else
            {
                Log($"{mismatches} of {channels.Count} channel(s) did not verify - see log above.");
                SetComplete(false, $"{mismatches} channel(s) did not verify.");
            }
        }
        catch (Exception ex)
        {
            Log($"ERROR writing: {ex.Message}");
            SetComplete(false, ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }
}
