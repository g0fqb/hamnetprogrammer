using HamNetProgrammer.Core.Radios.Ferrite;
using HamNetProgrammer.Core.Radios.Uniden;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>Works out which library frequencies are likely to be heard here, and shows how they would fill the banks.</summary>
public static class SuggestChannelsDialog
{
    private const double DefaultMiles = 60;

    /// <param name="current">The Radio panel's channels, whose banks would be replaced.</param>
    /// <returns>The channels and the number of banks, from bank 1, that they replace. Null if cancelled.</returns>
    public static async Task<(IReadOnlyList<Bc125Channel> Channels, int Banks)?> ShowAsync(XamlRoot xamlRoot,
        IReadOnlyList<Bc125LibraryChannel> library, IReadOnlyList<Bc125Channel> current, bool connected)
    {
        var grey = new SolidColorBrush(ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0));
        var orange = new SolidColorBrush(ColorHelper.FromArgb(255, 0xe0, 0x92, 0x4a));

        var locatorBox = new TextBox { Header = "Your locator", PlaceholderText = "e.g. IO91WM", Text = AddRepeatersDialog.SavedLocator(), CharacterCasing = CharacterCasing.Upper, MaxLength = 6, Width = 130 };
        var milesBox = new NumberBox { Header = "Airfields within (miles)", Value = DefaultMiles, Minimum = 5, Maximum = 500, SmallChange = 5, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline, Width = 170 };
        var banksBox = new NumberBox { Header = "Fill banks 1 to", Value = Bc125Banks.BankCount, Minimum = 1, Maximum = Bc125Banks.BankCount, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline, Width = 150 };
        var optionsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        foreach (var element in new FrameworkElement[] { locatorBox, milesBox, banksBox }) optionsRow.Children.Add(element);

        // A group bigger than a bank starts unticked, so a long list doesn't crowd out everything else.
        var groupBoxes = library.Where(c => c.Mine || c.Group.Length > 0).GroupBy(c => c.Group, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new CheckBox { Tag = g.Key, DataContext = g.Count(), Content = $"{(g.Key.Length > 0 ? g.Key : "No group")} ({g.Count()})", IsChecked = g.Count() <= Bc125Banks.ChannelsPerBank })
            .ToList();
        var groupPanel = new StackPanel();
        var businessCount = library.Count(c => c.Latitude is not null);
        var businessBox = new CheckBox { Content = $"Local businesses, where there's room ({businessCount})", IsChecked = true, Visibility = businessCount > 0 ? Visibility.Visible : Visibility.Collapsed };
        if (groupBoxes.Count > 0) groupPanel.Children.Add(new TextBlock { Text = "Your groups to include" });
        foreach (var box in groupBoxes) groupPanel.Children.Add(box);
        groupPanel.Children.Add(businessBox);

        var planText = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var leftOutText = new TextBlock { FontSize = 12, Foreground = grey, TextWrapping = TextWrapping.Wrap };
        var warningText = new TextBlock { FontSize = 12, Foreground = orange, TextWrapping = TextWrapping.Wrap };

        var panel = new StackPanel { Spacing = 12, Width = 480 };
        panel.Children.Add(new TextBlock
        {
            Text = "Picks nearby airfields, and aircraft in the air wherever they are, since those carry a long way. Anything you've marked as heard is always included.",
            FontSize = 12, Foreground = grey, TextWrapping = TextWrapping.Wrap,
        });
        foreach (var element in new UIElement[] { optionsRow, groupPanel, planText, leftOutText, warningText }) panel.Children.Add(element);

        var dialog = new ContentDialog
        {
            Title = "Suggest for Me",
            Content = new ScrollViewer { Content = panel, MaxHeight = 560, Padding = new Thickness(0, 0, 16, 0) },
            PrimaryButtonText = "Put in Radio List",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot,
        };

        ScannerSuggestion.Plan? plan = null;
        var banks = Bc125Banks.BankCount;
        void Refresh()
        {
            plan = null;
            leftOutText.Text = warningText.Text = "";
            if (FerriteExport.LocatorToLatLon(locatorBox.Text) is not { } here)
                planText.Text = "Type your locator, such as IO91WM, to see what's near you.";
            else
            {
                banks = double.IsNaN(banksBox.Value) ? Bc125Banks.BankCount : (int)banksBox.Value;
                var miles = double.IsNaN(milesBox.Value) ? DefaultMiles : milesBox.Value;
                var groups = groupBoxes.Where(b => b.IsChecked == true).Select(b => (string)b.Tag).ToHashSet(StringComparer.OrdinalIgnoreCase);
                plan = ScannerSuggestion.Build(library, new(here.Lat, here.Lon, miles, groups, banks, businessBox.IsChecked == true), current);
                planText.Text = plan.Channels.Count == 0 ? "Nothing suitable found."
                    : $"{plan.Channels.Count} channels:\n" + string.Join("\n", plan.Banks.Select(b => $"Bank {b.Number}: {b.Contents} ({b.Count})"));

                var leftOut = new List<string>();
                if (plan.TooFar > 0) leftOut.Add($"{plan.TooFar} too far away");
                if (plan.NoRoom > 0) leftOut.Add($"{plan.NoRoom} that didn't fit");
                if (plan.NoPlace > 0) leftOut.Add($"{plan.NoPlace} that don't say where they are");
                if (leftOut.Count > 0) leftOutText.Text = "Left out: " + string.Join(", ", leftOut) + "."
                    + (plan.NoPlace > 0 ? " For military ones, import UKAFG's CSV or Excel file again to fill in the places." : "");

                var last = Bc125Banks.GetChannelRange(banks).Last;
                var replaced = current.Count(c => c.Index <= last);
                var warnings = new List<string>();
                foreach (var big in groupBoxes.Where(b => b.IsChecked == true && (int)b.DataContext > Bc125Banks.ChannelsPerBank))
                {
                    var without = ScannerSuggestion.Build(library, new(here.Lat, here.Lon, miles, groups.Where(g => !g.Equals((string)big.Tag, StringComparison.OrdinalIgnoreCase)).ToHashSet(StringComparer.OrdinalIgnoreCase), banks, businessBox.IsChecked == true), current);
                    var lost = without.Airborne - plan.Airborne;
                    if (lost > 0) warnings.Add($"Including {(((string)big.Tag).Length > 0 ? big.Tag : "the ones with no group")} leaves out {lost} aircraft channels that would otherwise fit.");
                }
                if (replaced > 0) warnings.Add($"This replaces the {replaced} channels now in {(banks == 1 ? "bank 1" : $"banks 1 to {banks}")} of the Radio list. To keep a bank, cancel and use Save Bank as Preset first.");
                if (!connected) warnings.Add("The scanner isn't connected, so its present channels aren't shown. Connect first if you want to keep any of them.");
                warningText.Text = string.Join("\n", warnings);
            }
            dialog.IsPrimaryButtonEnabled = plan is { Channels.Count: > 0 };
        }
        locatorBox.TextChanged += (_, _) => Refresh();
        milesBox.ValueChanged += (_, _) => Refresh();
        banksBox.ValueChanged += (_, _) => Refresh();
        foreach (var box in groupBoxes.Append(businessBox)) box.Click += (_, _) => Refresh();
        Refresh();

        if (await dialog.ShowAsync() != ContentDialogResult.Primary || plan is null) return null;
        AddRepeatersDialog.RememberLocator(locatorBox.Text);
        return (plan.Channels, banks);
    }
}
