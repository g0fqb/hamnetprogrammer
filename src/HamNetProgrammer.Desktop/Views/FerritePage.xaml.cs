using System.Collections.ObjectModel;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using HamNetProgrammer.Core.Radios.Ferrite;
using HamNetProgrammer.Desktop.Utils;

namespace HamNetProgrammer.Desktop.Views;

/// <summary>
/// Channel files for a Radtel RT-950 Pro running Ferrite firmware (ferritefw.dev). Builds local repeaters
/// (ukrepeater.net), simplex, PMR446 and the user's UKAFG scanner lists into zones, and exports a .ferrite codeplug
/// for Ferrite Console plus CHIRP CSVs. It never talks to the radio: Ferrite Console does the writing, with its own
/// backup, diff and read-back, and runs the radio's own checks on every record first.
///
/// The page's choices persist in data/ferrite_export.json, so the next refresh is: download new lists, Add, Export.
/// </summary>
public sealed partial class FerritePage : Page
{
    private static readonly SolidColorBrush NeutralBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0));
    private static readonly SolidColorBrush GoodBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x6b, 0xb0, 0xb8));
    private static readonly SolidColorBrush StaleBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0xe0, 0x92, 0x4a));
    private static readonly SolidColorBrush ErrorBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0xe9, 0x45, 0x60));

    private readonly ObservableCollection<ListRow> _lists = [];
    private string? _repeaterPath;
    private string _outputDir = AppPaths.FerriteDefaultOutputDirectory;
    private string? _lastExportFolder;
    private bool _loading;

    public FerritePage()
    {
        this.InitializeComponent();
        this.NavigationCacheMode = Microsoft.UI.Xaml.Navigation.NavigationCacheMode.Enabled;
        ListsView.ItemsSource = _lists;
        LoadSettings();
        this.Unloaded += (_, _) => SaveSettings();
        CallsignBox.LostFocus += (_, _) => SaveSettings();
        LocatorBox.LostFocus += (_, _) => SaveSettings();
        RadiusBox.ValueChanged += (_, _) => SaveSettings();
        SimplexCheck.Click += (_, _) => SaveSettings();
        PmrCheck.Click += (_, _) => SaveSettings();
        MineCheck.Click += (_, _) => SaveSettings();
        SuggestedCheck.Click += (_, _) => SaveSettings();
        AirfieldMilesBox.ValueChanged += (_, _) => SaveSettings();
    }

    // ---- Row model ----

    private sealed class ListRow
    {
        public required string Path { get; init; }
        public string ZoneName { get; set; } = "";
        public string FileName => System.IO.Path.GetFileName(Path);
        private DateTime? Written => File.Exists(Path) ? File.GetLastWriteTime(Path) : null;
        public string Age => Written is DateTime w
            ? w.ToString("d MMM yyyy", CultureInfo.CurrentCulture) + ((DateTime.Now - w).TotalDays > 31 ? " (old)" : "")
            : "missing";
        public Brush AgeBrush => Written is not DateTime w ? ErrorBrush : (DateTime.Now - w).TotalDays > 31 ? StaleBrush : NeutralBrush;
        public override string ToString() => $"{ZoneName}: {FileName}";
    }

    // ---- Settings ----

    private void LoadSettings()
    {
        _loading = true;
        var o = FerriteExportOptions.Load(AppPaths.FerriteSettingsPath);
        CallsignBox.Text = o.Callsign;
        LocatorBox.Text = o.Locator;
        RadiusBox.Value = o.RadiusKm;
        SimplexCheck.IsChecked = o.IncludeSimplex;
        PmrCheck.IsChecked = o.IncludePmr446;
        MineCheck.IsChecked = o.IncludeMine;
        SuggestedCheck.IsChecked = o.IncludeSuggested;
        AirfieldMilesBox.Value = o.SuggestedAirfieldMiles;
        _repeaterPath = o.RepeaterListPath;
        if (!string.IsNullOrWhiteSpace(o.OutputDirectory)) _outputDir = o.OutputDirectory;
        _lists.Clear();
        foreach (var l in o.Lists) _lists.Add(new ListRow { Path = l.Path, ZoneName = l.ZoneName });
        _loading = false;
        UpdateRepeaterText();
        OutputFolderText.Text = _outputDir;
    }

    private FerriteExportOptions CurrentOptions() => new()
    {
        Callsign = CallsignBox.Text.Trim(),
        Locator = LocatorBox.Text.Trim(),
        RadiusKm = double.IsNaN(RadiusBox.Value) ? 45 : RadiusBox.Value,
        RepeaterListPath = _repeaterPath,
        IncludeSimplex = SimplexCheck.IsChecked == true,
        IncludePmr446 = PmrCheck.IsChecked == true,
        IncludeMine = MineCheck.IsChecked == true,
        IncludeSuggested = SuggestedCheck.IsChecked == true,
        SuggestedAirfieldMiles = double.IsNaN(AirfieldMilesBox.Value) ? 60 : AirfieldMilesBox.Value,
        Lists = _lists.Select(r => new FerriteListSource(FerriteCodeplug.MapName(r.ZoneName.Length > 0 ? r.ZoneName : "List"), r.Path)).ToList(),
        OutputDirectory = _outputDir,
    };

    private void SaveSettings()
    {
        if (_loading) return;
        try { CurrentOptions().Save(AppPaths.FerriteSettingsPath); }
        catch (IOException) { /* best effort: the choices are only a convenience */ }
    }

    private void OnLocatorChanged(object sender, TextChangedEventArgs e) => UpdateRepeaterText();

    private void UpdateRepeaterText()
    {
        if (_repeaterPath is null)
        {
            RepeaterFileText.Text = "No repeater list: repeater zones left out.";
            RepeaterFileText.Foreground = NeutralBrush;
            return;
        }
        if (!File.Exists(_repeaterPath))
        {
            RepeaterFileText.Text = $"Missing: {_repeaterPath}";
            RepeaterFileText.Foreground = ErrorBrush;
            return;
        }
        var w = File.GetLastWriteTime(_repeaterPath);
        var old = (DateTime.Now - w).TotalDays > 31;
        RepeaterFileText.Text = $"{Path.GetFileName(_repeaterPath)}, downloaded {w.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}{(old ? " (old: download again)" : "")}";
        RepeaterFileText.Foreground = old ? StaleBrush : GoodBrush;
        if (FerriteExport.LocatorToLatLon(LocatorBox.Text) is null && LocatorBox.Text.Trim().Length > 0)
        {
            RepeaterFileText.Text += "\nLocator not recognised (use e.g. IO93FD).";
            RepeaterFileText.Foreground = ErrorBrush;
        }
    }

    // ---- Repeaters ----

    private async void OnDownloadRepeatersClicked(object sender, RoutedEventArgs e)
    {
        DownloadRepeatersButton.IsEnabled = false;
        SetStatus("Downloading the repeater list from ukrepeater.net...", NeutralBrush);
        try
        {
            var dest = Path.Combine(AppPaths.FerriteDownloadsDirectory, $"ukrepeater_{DateTime.Now:yyyy-MM-dd}.csv");
            await FerriteExport.DownloadRepeaterListAsync(dest);
            _repeaterPath = dest;
            UpdateRepeaterText();
            SaveSettings();
            SetStatus("Repeater list downloaded.", GoodBrush);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or IOException)
        {
            SetStatus($"Download failed: {ex.Message}", ErrorBrush);
        }
        finally
        {
            DownloadRepeatersButton.IsEnabled = true;
        }
    }

    private async void OnBrowseRepeatersClicked(object sender, RoutedEventArgs e)
    {
        var file = await PickCsv(multiple: false);
        if (file.Count == 0) return;
        _repeaterPath = file[0];
        UpdateRepeaterText();
        SaveSettings();
    }

    private void OnClearRepeatersClicked(object sender, RoutedEventArgs e)
    {
        _repeaterPath = null;
        UpdateRepeaterText();
        SaveSettings();
    }

    // ---- Frequency lists ----

    private async void OnAddListsClicked(object sender, RoutedEventArgs e)
    {
        var files = await PickCsv(multiple: true);
        foreach (var f in files)
        {
            if (_lists.Any(r => string.Equals(r.Path, f, StringComparison.OrdinalIgnoreCase))) continue;
            try
            {
                var r = FrequencyListReader.ReadScannerList(f); // check it's a list we can read before adding
                _lists.Add(new ListRow { Path = f, ZoneName = FerriteExport.SuggestZoneName(f) });
                SetStatus($"Added {Path.GetFileName(f)}: {r.Channels.Count} channel(s).", GoodBrush);
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException)
            {
                SetStatus(ex.Message, ErrorBrush);
            }
        }
        SaveSettings();
    }

    private void OnRemoveListClicked(object sender, RoutedEventArgs e)
    {
        if (ListsView.SelectedItem is ListRow row) _lists.Remove(row);
        SaveSettings();
    }

    private void OnMoveUpClicked(object sender, RoutedEventArgs e) => Move(-1);
    private void OnMoveDownClicked(object sender, RoutedEventArgs e) => Move(+1);

    private void Move(int by)
    {
        if (ListsView.SelectedItem is not ListRow row) return;
        var i = _lists.IndexOf(row);
        var j = i + by;
        if (j < 0 || j >= _lists.Count) return;
        _lists.Move(i, j);
        ListsView.SelectedItem = row;
        SaveSettings();
    }

    private async Task<List<string>> PickCsv(bool multiple)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        picker.FileTypeFilter.Add(".csv");
        if (multiple) picker.FileTypeFilter.Add(".xlsx"); // frequency lists; the repeater list is only ever CSV
        picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.Downloads;
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
        if (multiple)
            return (await picker.PickMultipleFilesAsync()).Select(f => f.Path).ToList();
        var one = await picker.PickSingleFileAsync();
        return one is null ? [] : [one.Path];
    }

    // ---- Output and export ----

    private async void OnChooseFolderClicked(object sender, RoutedEventArgs e)
    {
        var picker = new Windows.Storage.Pickers.FolderPicker();
        picker.FileTypeFilter.Add("*");
        picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary;
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
        var folder = await picker.PickSingleFolderAsync();
        if (folder is null) return;
        _outputDir = folder.Path;
        OutputFolderText.Text = _outputDir;
        SaveSettings();
    }

    private void OnOpenFolderClicked(object sender, RoutedEventArgs e)
    {
        var dir = _lastExportFolder ?? _outputDir;
        Directory.CreateDirectory(dir);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
    }

    private void OnPreviewClicked(object sender, RoutedEventArgs e) => Run(export: false);

    private void OnExportClicked(object sender, RoutedEventArgs e) => Run(export: true);

    private async void Run(bool export)
    {
        SaveSettings();
        var o = CurrentOptions();
        PreviewButton.IsEnabled = ExportButton.IsEnabled = false;
        SetStatus(export ? "Exporting..." : "Building preview...", NeutralBrush);
        try
        {
            var (plan, result) = await Task.Run(() =>
            {
                List<HamNetProgrammer.Core.Import.MyFrequency> mine = [];
                List<HamNetProgrammer.Core.Radios.Uniden.Bc125LibraryChannel>? all = null;
                if (o.IncludeMine || o.IncludeSuggested)
                {
                    using var library = HamNetProgrammer.Core.Radios.Uniden.Bc125LibraryDatabase.OpenOrCreate(AppPaths.Bc125LibraryDbPath);
                    if (o.IncludeMine) mine = HamNetProgrammer.Core.Radios.Uniden.Bc125LibraryDatabase.LoadMine(library);
                    if (o.IncludeSuggested) all = HamNetProgrammer.Core.Radios.Uniden.Bc125LibraryDatabase.Search(library, null, null, null);
                }
                var p = FerriteExport.BuildPlan(o, mine, all);
                return (p, export ? FerriteExport.Write(p, o.Callsign, _outputDir) : null);
            });
            ShowPlan(plan, result);
            if (plan.ChannelCount == 0)
                SetStatus("Nothing to export: add a repeater list, a frequency list or tick Simplex/PMR446.", StaleBrush);
            else if (result is null)
                SetStatus($"{plan.Zones.Count} zones, {plan.ChannelCount} channels. Press Export Files to write them.", GoodBrush);
            else
            {
                _lastExportFolder = _outputDir;
                SetStatus($"Exported {plan.ChannelCount} channels in {plan.Zones.Count} zones to {Path.GetFileName(result.FerritePath)}.", GoodBrush);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or ArgumentException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            SetStatus(ex.Message, ErrorBrush);
        }
        finally
        {
            PreviewButton.IsEnabled = ExportButton.IsEnabled = true;
        }
    }

    private void ShowPlan(FerriteExportPlan plan, FerriteExportResult? result)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"{plan.Zones.Count} zone(s), {plan.ChannelCount} of the radio's {FerriteCodeplug.MaxChannels} channels:");
        for (var i = 0; i < plan.Zones.Count; i++)
        {
            var z = plan.Zones[i];
            var key = i < 10 ? $"key {i}" : "      ";
            sb.AppendLine($"  {i + 1,2}  {z.Name,-16} {z.Channels.Count,4}   {key}");
        }
        sb.AppendLine("  (key = the digit that adds the zone to a running scan)");
        if (result is not null)
        {
            sb.AppendLine();
            sb.AppendLine($"Ferrite: {result.FerritePath}");
            sb.AppendLine($"CHIRP:   {result.ChirpDirectory}");
        }
        if (plan.Notes.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"{plan.Notes.Count} note(s):");
            foreach (var n in plan.Notes) sb.AppendLine($"  {n}");
        }
        LogText.Text = sb.ToString();
        LogScrollViewer.ChangeView(null, 0, null);
    }

    private void SetStatus(string text, Brush brush)
    {
        StatusText.Text = text;
        StatusText.Foreground = brush;
    }
}
