using HamNetProgrammer.Core.Import;
using HamNetProgrammer.Core.Radios.Ferrite;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>Fetches nearby business radio frequencies from Ofcom's public register.</summary>
public static class OfcomDialog
{
    private const double DefaultMiles = 15;

    /// <returns>What was found, or null if cancelled.</returns>
    public static async Task<IReadOnlyList<OfcomBusiness>?> ShowAsync(XamlRoot xamlRoot)
    {
        var locatorBox = new TextBox { Header = "Your locator", PlaceholderText = "e.g. IO91WM", Text = AddRepeatersDialog.SavedLocator(), CharacterCasing = CharacterCasing.Upper, MaxLength = 6, Width = 150 };
        var milesBox = new NumberBox { Header = "Within (miles)", Value = DefaultMiles, Minimum = 1, Maximum = 50, SmallChange = 5, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline, Width = 170 };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        row.Children.Add(locatorBox);
        row.Children.Add(milesBox);
        var bar = new ProgressBar { Maximum = 100, Visibility = Visibility.Collapsed };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, MinHeight = 34 };
        var panel = new StackPanel { Spacing = 12, Width = 440 };
        panel.Children.Add(new TextBlock
        {
            Text = "Shops, farms, quarries, security and other local users, from Ofcom's public licence register. Only analogue speech is listed. The download is about 54 MB, and your location stays on this PC.",
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7,
        });
        foreach (var element in new UIElement[] { row, bar, status }) panel.Children.Add(element);
        var dialog = new ContentDialog
        {
            Title = "Get Local Business List", Content = panel, PrimaryButtonText = "Get List", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = xamlRoot,
        };

        IReadOnlyList<OfcomBusiness>? found = null;
        using var cancel = new CancellationTokenSource();
        void Refresh() => dialog.IsPrimaryButtonEnabled = FerriteExport.LocatorToLatLon(locatorBox.Text) is not null;
        locatorBox.TextChanged += (_, _) => Refresh();
        Refresh();
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            args.Cancel = true; // stays open to show progress, and closes itself when done
            if (FerriteExport.LocatorToLatLon(locatorBox.Text) is not { } here) return;
            var miles = double.IsNaN(milesBox.Value) ? DefaultMiles : milesBox.Value;
            dialog.IsPrimaryButtonEnabled = locatorBox.IsEnabled = milesBox.IsEnabled = false;
            bar.Value = 0;
            bar.Visibility = Visibility.Visible;
            status.Text = "Getting the list from Ofcom...";
            try
            {
                var progress = new Progress<int>(p => bar.Value = p);
                var list = await Task.Run(() => OfcomBusinessRadio.DownloadNearbyAsync(here.Lat, here.Lon, miles, progress, cancel.Token));
                if (cancel.IsCancellationRequested) return;
                if (list.Count > 0)
                {
                    AddRepeatersDialog.RememberLocator(locatorBox.Text);
                    found = list;
                    dialog.Hide();
                    return;
                }
                status.Text = "Nothing analogue is licensed that close. Try a longer distance.";
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException)
            {
                status.Text = $"Couldn't get the list: {ex.Message}";
            }
            bar.Visibility = Visibility.Collapsed;
            dialog.IsPrimaryButtonEnabled = locatorBox.IsEnabled = milesBox.IsEnabled = true;
        };
        dialog.CloseButtonClick += (_, _) => cancel.Cancel();
        await dialog.ShowAsync();
        cancel.Cancel(); // also covers Esc
        return found;
    }
}
