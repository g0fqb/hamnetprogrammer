using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using HamNetProgrammer.Core.Data;
using HamNetProgrammer.Core.Diagnostics;
using HamNetProgrammer.Desktop.Utils;

namespace HamNetProgrammer.Desktop.Views;

/// <summary>
/// Runs CodeplugHealthCheck's small, high-confidence set of structural checks against the current
/// database and shows the results - a good first step after Read Codeplug, since a first read
/// against a radio with years of CPS/RT Systems history can easily surface real inconsistencies
/// (leftover duplicate channels, drifted lists) that are otherwise invisible without SQL.
/// </summary>
public sealed partial class HealthCheckPage : Page
{
    public HealthCheckPage()
    {
        this.InitializeComponent();
        this.NavigationCacheMode = Microsoft.UI.Xaml.Navigation.NavigationCacheMode.Enabled;
    }

    private void OnRunClicked(object sender, RoutedEventArgs e) => RunCheck();

    private void RunCheck(string? heading = null)
    {
        RunButton.IsEnabled = false;
        RemoveSparesButton.Visibility = Visibility.Collapsed;
        ResultsText.Text = "Running...";

        try
        {
            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            var findings = CodeplugHealthCheck.Run(db);
            var spares = DuplicateChannelCleaner.Find(db).Sum(g => g.Spare.Count);
            if (spares > 0)
            {
                RemoveSparesButton.Content = spares == 1 ? "Remove 1 Spare Channel..." : $"Remove {spares} Spare Channels...";
                RemoveSparesButton.Visibility = Visibility.Visible;
            }

            var sb = new StringBuilder();
            if (heading is not null) sb.AppendLine(heading).AppendLine();
            if (findings.Count == 0)
            {
                ResultsText.Text = sb.Append("No issues found.").ToString();
                return;
            }

            sb.AppendLine($"{findings.Count} category(ies) with findings:");
            sb.AppendLine();
            foreach (var finding in findings)
            {
                sb.AppendLine($"{finding.Category}");
                sb.AppendLine($"  {finding.Summary}");
                foreach (var detail in finding.Details)
                    sb.AppendLine($"    - {detail}");
                sb.AppendLine();
            }
            ResultsText.Text = sb.ToString();
        }
        catch (Exception ex)
        {
            ResultsText.Text = $"Error: {ex.Message}";
        }
        finally
        {
            RunButton.IsEnabled = true;
        }
    }

    private async void OnRemoveSparesClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            IReadOnlyList<DuplicateChannelGroup> groups;
            using (var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath))
                groups = DuplicateChannelCleaner.Find(db);
            if (groups.Count == 0)
            {
                RunCheck();
                return;
            }

            var content = new StackPanel { Spacing = 10, MaxWidth = 460 };
            content.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Text = "These channels are exact copies of another one, and nothing uses them. One of each is kept. A copy of your codeplug is saved first.",
            });
            content.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Text = string.Join("\n", groups.Select(g => $"{g.Name}: keep {string.Join(", ", g.Kept)}, remove {string.Join(", ", g.Spare)}")),
            });
            var dialog = new ContentDialog
            {
                Title = "Remove Spare Channels",
                Content = new ScrollViewer { Content = content },
                PrimaryButtonText = "Remove",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = this.XamlRoot,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

            int removed;
            string copyName;
            using (var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath))
            {
                copyName = CodeplugCopy.Save(db, "removing_spares");
                removed = DuplicateChannelCleaner.RemoveSpares(db);
            }
            RunCheck($"Removed {(removed == 1 ? "1 spare channel" : $"{removed} spare channels")}. The codeplug as it was is saved as {copyName}. Write your codeplug to clear them from the radio too.");
        }
        catch (Exception ex)
        {
            ResultsText.Text = $"Could not remove the spare channels: {ex.Message}";
        }
    }

    private async void OnImportMmdvmLogClicked(object sender, RoutedEventArgs e)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        picker.FileTypeFilter.Add(".log");
        picker.FileTypeFilter.Add(".txt");
        picker.FileTypeFilter.Add("*");
        picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder;
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;

        MmdvmImportButton.IsEnabled = false;
        RemoveSparesButton.Visibility = Visibility.Collapsed;
        ResultsText.Text = "Reading log...";

        try
        {
            var logText = await Windows.Storage.FileIO.ReadTextAsync(file);
            var snapshot = MmdvmLogParser.Parse(logText);

            using var db = CodeplugDatabase.OpenOrCreate(AppPaths.CodeplugDbPath);
            var result = MmdvmCrossCheck.Run(db, snapshot);

            ResultsText.Text = MmdvmCrossCheck.Format(snapshot, result);
        }
        catch (Exception ex)
        {
            ResultsText.Text = $"Error: {ex.Message}";
        }
        finally
        {
            MmdvmImportButton.IsEnabled = true;
        }
    }
}
