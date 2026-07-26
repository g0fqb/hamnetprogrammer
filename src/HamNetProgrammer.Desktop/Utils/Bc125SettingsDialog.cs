using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using HamNetProgrammer.Core.Radios.Uniden;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>
/// Editor for the BC125AT/UBC125XLT's own device settings (backlight, beep, volume, etc.) -
/// distinct from ScannerPage's channel import/write flow. Reads current values live off the
/// connected scanner (background thread - this is serial I/O, same discipline as every other radio
/// call in this app) and writes back only on Save.
///
/// Scoped to the settings most relevant to day-to-day use and to the bank-routing workflow (Scan
/// Bank Enable). Close Call, Service/Custom Search banks, the global lockout list, battery charge
/// time, and Clear All Memory aren't exposed here yet - deliberately left for a later pass rather
/// than turning this into an unusable everything-dialog on day one.
/// </summary>
public static class Bc125SettingsDialog
{
    private sealed record BacklightOption(Bc125BacklightEvent Value, string Display);
    private sealed record PriorityOption(Bc125PriorityMode Value, string Display);
    private sealed record DelayOption(int Seconds, string Display);

    private static readonly BacklightOption[] BacklightOptions =
    [
        new(Bc125BacklightEvent.AlwaysOff, "Always Off"),
        new(Bc125BacklightEvent.AlwaysOn, "Always On"),
        new(Bc125BacklightEvent.Squelch, "On with Squelch"),
        new(Bc125BacklightEvent.KeyPress, "On with Keypress"),
        new(Bc125BacklightEvent.KeyPlusSquelch, "Keypress + Squelch"),
    ];

    private static readonly PriorityOption[] PriorityOptions =
    [
        new(Bc125PriorityMode.Off, "Off"),
        new(Bc125PriorityMode.On, "Priority Scan"),
        new(Bc125PriorityMode.PlusOn, "Priority Plus (priority channels only)"),
        new(Bc125PriorityMode.Dnd, "Priority DND (checks only when idle)"),
    ];

    private static readonly DelayOption[] DelayOptions = Bc125Channel.ValidDelaySeconds
        .Select(s => new DelayOption(s, s switch
        {
            -10 => "-10s (stop 10s then auto-resume)",
            -5 => "-5s (stop 5s then auto-resume)",
            0 => "0s (resume immediately)",
            _ => $"{s}s (wait for reply)",
        }))
        .ToArray();

    public static async Task ShowAsync(XamlRoot xamlRoot, Bc125Transport radio, Action<string> log)
    {
        log("Reading current settings from scanner...");
        var (backlight, keyBeep, bandPlan, priority, volume, squelch, contrast, weatherAlert, search, scanBanks) =
            await Task.Run(() => (
                radio.GetBacklight(),
                radio.GetKeyBeep(),
                radio.GetBandPlan(),
                radio.GetPriorityMode(),
                radio.GetVolume(),
                radio.GetSquelch(),
                radio.GetLcdContrast(),
                radio.GetWeatherAlertPriority(),
                radio.GetSearchCloseCallSettings(),
                radio.GetScanChannelGroupsEnabled()));

        var backlightCombo = new ComboBox
        {
            ItemsSource = BacklightOptions, DisplayMemberPath = "Display",
            SelectedItem = BacklightOptions.First(o => o.Value == backlight),
        };
        var keyLockedCheck = new CheckBox { Content = "Key lock on", IsChecked = keyBeep.KeyLocked };
        var beepAutoCheck = new CheckBox { Content = "Auto (unchecked = Off)", IsChecked = keyBeep.Level == 0 };
        var bandPlanCombo = new ComboBox
        {
            ItemsSource = new[] { "USA", "Canada" },
            SelectedIndex = bandPlan == Bc125BandPlan.Canada ? 1 : 0,
        };
        var priorityCombo = new ComboBox
        {
            ItemsSource = PriorityOptions, DisplayMemberPath = "Display",
            SelectedItem = PriorityOptions.First(o => o.Value == priority),
        };
        NumberBox LevelBox(double value, double min, double max) => new()
        {
            Value = value, Minimum = min, Maximum = max, SmallChange = 1,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, Width = 120,
        };
        var volumeBox = LevelBox(volume, 0, 15);
        var squelchBox = LevelBox(squelch, 0, 15);
        var contrastBox = LevelBox(contrast, 1, 15);
        var weatherAlertCheck = new CheckBox { Content = "Weather alert priority on", IsChecked = weatherAlert };
        var delayCombo = new ComboBox
        {
            ItemsSource = DelayOptions, DisplayMemberPath = "Display",
            SelectedItem = DelayOptions.First(o => o.Seconds == search.DelaySeconds),
        };
        var codeSearchCheck = new CheckBox { Content = "Search for CTCSS/DCS on stop", IsChecked = search.CtcssDcsSearch };

        // A single horizontal StackPanel of 10 checkboxes overflowed the dialog's fixed width with
        // no wrapping, silently clipping banks 4-10/0 out of view (confirmed the hard way) - a
        // 5-column Grid guarantees two full rows regardless of dialog width.
        var scanBankChecks = new CheckBox[10];
        var scanBankPanel = new Grid { ColumnSpacing = 4, RowSpacing = 4 };
        for (var col = 0; col < 5; col++) scanBankPanel.ColumnDefinitions.Add(new ColumnDefinition());
        scanBankPanel.RowDefinitions.Add(new RowDefinition());
        scanBankPanel.RowDefinitions.Add(new RowDefinition());
        for (var i = 0; i < 10; i++)
        {
            // LCD icon order is 1-9 then 0 - label matches what the scanner itself shows.
            var label = i == 9 ? "0" : (i + 1).ToString();
            scanBankChecks[i] = new CheckBox { Content = label, IsChecked = scanBanks[i], Padding = new Thickness(4, 0, 4, 0) };
            Grid.SetRow(scanBankChecks[i], i / 5);
            Grid.SetColumn(scanBankChecks[i], i % 5);
            scanBankPanel.Children.Add(scanBankChecks[i]);
        }

        var form = new StackPanel { Spacing = 10 };
        form.Children.Add(FormField.SectionHeader("Display / Audio"));
        form.Children.Add(FormField.Row("Backlight", backlightCombo, null));
        form.Children.Add(FormField.Row("LCD Contrast", contrastBox, "1-15."));
        form.Children.Add(FormField.Row("Volume", volumeBox, "0-15. Not restricted to Program Mode."));
        form.Children.Add(FormField.Row("Squelch", squelchBox, "0=Open, 1-14, 15=Close."));
        form.Children.Add(FormField.Row("Key Beep", beepAutoCheck, "Beep level: Auto or Off (the protocol only documents these two)."));
        form.Children.Add(FormField.Row("Keypad", keyLockedCheck, null));

        form.Children.Add(FormField.SectionHeader("Scanning"));
        form.Children.Add(FormField.Row("Band Plan", bandPlanCombo, "Affects frequency step - set before programming channel frequencies."));
        form.Children.Add(FormField.Row("Priority Mode", priorityCombo, null));
        form.Children.Add(FormField.Row("Scan Delay", delayCombo, "Applies to Search/Close Call - CIN channel delay is set per-channel."));
        form.Children.Add(FormField.Row("", codeSearchCheck, null));
        form.Children.Add(FormField.Row("Weather", weatherAlertCheck, null));

        form.Children.Add(FormField.SectionHeader("Scan Banks Enabled"));
        form.Children.Add(FormField.Row("Banks", scanBankPanel,
            "Which of the 10 channel storage banks scan when you press Scan on the radio - doesn't affect writing/reading channels."));

        var scrollViewer = new ScrollViewer
        {
            Content = form,
            Height = 440,
            Width = 460,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };

        var dialog = new ContentDialog
        {
            Title = "Scanner Settings",
            Content = scrollViewer,
            PrimaryButtonText = "Save to Scanner",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot,
        };

        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary)
        {
            log("Settings dialog cancelled - nothing changed.");
            return;
        }

        var newBacklight = ((BacklightOption)backlightCombo.SelectedItem).Value;
        var newKeyBeep = new Bc125KeyBeepSettings(beepAutoCheck.IsChecked == true ? 0 : 99, keyLockedCheck.IsChecked == true);
        var newBandPlan = bandPlanCombo.SelectedIndex == 1 ? Bc125BandPlan.Canada : Bc125BandPlan.Usa;
        var newPriority = ((PriorityOption)priorityCombo.SelectedItem).Value;
        var newVolume = (int)ValueOrDefault(volumeBox, volume);
        var newSquelch = (int)ValueOrDefault(squelchBox, squelch);
        var newContrast = (int)ValueOrDefault(contrastBox, contrast);
        var newWeatherAlert = weatherAlertCheck.IsChecked == true;
        var newDelay = ((DelayOption)delayCombo.SelectedItem).Seconds;
        var newCodeSearch = codeSearchCheck.IsChecked == true;
        var newScanBanks = scanBankChecks.Select(c => c.IsChecked == true).ToArray();

        log("Writing settings to scanner...");
        await Task.Run(() =>
        {
            radio.SetBacklight(newBacklight);
            radio.SetKeyBeep(newKeyBeep);
            radio.SetBandPlan(newBandPlan);
            radio.SetPriorityMode(newPriority);
            radio.SetVolume(newVolume);
            radio.SetSquelch(newSquelch);
            radio.SetLcdContrast(newContrast);
            radio.SetWeatherAlertPriority(newWeatherAlert);
            radio.SetSearchCloseCallSettings(new Bc125SearchCloseCallSettings(newDelay, newCodeSearch));
            radio.SetScanChannelGroupsEnabled(newScanBanks);
        });
        log("Settings saved to scanner.");
    }

    private static double ValueOrDefault(NumberBox box, double fallback) => double.IsNaN(box.Value) ? fallback : box.Value;
}
