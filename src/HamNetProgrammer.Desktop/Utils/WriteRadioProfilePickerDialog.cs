using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using HamNetProgrammer.Core.Data;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>
/// Asks which physical radio a Write Codeplug run is for, when more than one RadioProfiles row
/// shares the family being written to (e.g. two physical D878UVs) - the AT-D878UV identify command
/// returns a model/firmware string, not a serial number, so the app has no way to tell them apart
/// on its own. The answer picks both which zones get written (ZoneRadioTargets) and which cached
/// region hashes get compared for the reboot-skip optimization (LastWrittenRegionCache) - a wrong
/// answer here is a real risk (a false "unchanged, skip" against the wrong physical radio), so this
/// is asked explicitly every write rather than remembered/guessed.
/// </summary>
public static class WriteRadioProfilePickerDialog
{
    public static async Task<string?> ShowAsync(XamlRoot xamlRoot, List<RadioProfiles.Profile> profiles)
    {
        var radios = new RadioButtons { Header = "Which radio is this?" };
        foreach (var profile in profiles) radios.Items.Add(profile.Name);
        radios.SelectedIndex = 0;

        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(radios);
        panel.Children.Add(new TextBlock
        {
            Text = "More than one radio is set up for this family - pick correctly, since it decides both which zones get written and whether unchanged regions get skipped.",
            FontSize = 11,
            Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0)),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 280,
        });

        var dialog = new ContentDialog
        {
            Title = "Select Radio",
            Content = panel,
            PrimaryButtonText = "Continue",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return null;
        return radios.SelectedItem as string;
    }
}
