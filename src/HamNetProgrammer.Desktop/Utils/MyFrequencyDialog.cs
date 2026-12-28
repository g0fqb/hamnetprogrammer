using System.Globalization;
using HamNetProgrammer.Core.Import;
using HamNetProgrammer.Core.Radios.Uniden;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>Popups for the user's own frequencies on the Scanner page: one at a time, or a pasted list.</summary>
public static class MyFrequencyDialog
{
    private static readonly string[] Modes = ["Auto", "AM", "FM"];

    /// <returns>The frequency as entered, or null if cancelled.</returns>
    public static async Task<MyFrequency?> ShowEditAsync(XamlRoot xamlRoot, MyFrequency? existing)
    {
        var frequencyBox = new TextBox { PlaceholderText = "e.g. 417.500", Text = existing is null ? "" : MHz(existing.FrequencyHz) };
        var nameBox = new TextBox { MaxLength = MyFrequencyParser.MaxNameLength, PlaceholderText = "Up to 16 characters", Text = existing?.Name ?? "" };
        var modeBox = FormField.ClosedCombo(Modes, existing?.Modulation == Bc125Modulation.Nfm ? "Auto" : existing?.Modulation.ToString());
        var groupBox = new TextBox { PlaceholderText = "Optional", Text = existing?.Group ?? "" };
        var notesBox = new TextBox { PlaceholderText = "Optional", Text = existing?.Notes ?? "", TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MaxHeight = 90 };
        var problem = new TextBlock { FontSize = 12, Foreground = Brush(0xe0, 0x92, 0x4a), TextWrapping = TextWrapping.Wrap, MinHeight = 18 };

        var panel = new StackPanel { Spacing = 8, Width = 420 };
        panel.Children.Add(FormField.Row("Frequency (MHz)", frequencyBox, null));
        panel.Children.Add(FormField.Row("Name", nameBox, "What the scanner shows."));
        panel.Children.Add(FormField.Row("Mode", modeBox, "Auto lets the scanner choose the usual mode for the band. Use it for narrow FM (NFM) too: the scanner has no separate setting for that."));
        panel.Children.Add(FormField.Row("Group", groupBox, "To find related ones together, such as Polycon. Not sent to the scanner."));
        panel.Children.Add(FormField.Row("Notes", notesBox, "Where or when you heard it, for example. Not sent to the scanner."));
        panel.Children.Add(problem);

        var dialog = new ContentDialog
        {
            Title = existing is null ? "Add a Frequency" : "Edit Frequency",
            Content = panel,
            PrimaryButtonText = existing is null ? "Add" : "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot,
        };

        MyFrequency? result = null;
        dialog.PrimaryButtonClick += (_, args) =>
        {
            var hz = MyFrequencyParser.ParseMHz(frequencyBox.Text);
            var name = nameBox.Text.Trim();
            problem.Text = hz is null ? "Type the frequency in MHz, between 25 and 512, such as 417.500."
                : name.Length == 0 ? "Give it a name." : "";
            if (problem.Text.Length > 0) { args.Cancel = true; return; }
            result = new MyFrequency(name, hz!.Value, MyFrequencyParser.ParseMode((string)modeBox.SelectedItem) ?? Bc125Modulation.Auto,
                groupBox.Text.Trim(), notesBox.Text.Trim());
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? result : null;
    }

    /// <returns>The frequencies read from the pasted text, or null if cancelled.</returns>
    public static async Task<IReadOnlyList<MyFrequency>?> ShowPasteAsync(XamlRoot xamlRoot)
    {
        var grey = Brush(0x88, 0x96, 0xa0);
        var intro = new TextBlock
        {
            Text = "Paste from Excel, a web page or a message, one frequency per line, or type them. The columns can be in any order: name, frequency and mode.",
            FontSize = 12, Foreground = grey, TextWrapping = TextWrapping.Wrap,
        };
        var input = new TextBox
        {
            AcceptsReturn = true, Height = 170, FontFamily = new FontFamily("Consolas"), FontSize = 12,
            PlaceholderText = "SAR 1, 417.500, NFM", IsSpellCheckEnabled = false,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(input, "Frequencies to add");
        ScrollViewer.SetVerticalScrollBarVisibility(input, ScrollBarVisibility.Auto);
        var summary = new TextBlock { FontSize = 12, Foreground = grey, TextWrapping = TextWrapping.Wrap };
        var preview = new TextBlock { FontFamily = new FontFamily("Consolas"), FontSize = 12, IsTextSelectionEnabled = true };
        var previewScroll = new ScrollViewer { Content = preview, Height = 170, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };

        var listNameBox = new TextBox { Header = "Name this list", PlaceholderText = "e.g. Polycon", MaxLength = 40 };

        var panel = new StackPanel { Spacing = 8, Width = 500 };
        foreach (var element in new UIElement[] { intro, listNameBox, input, summary, previewScroll }) panel.Children.Add(element);

        var dialog = new ContentDialog
        {
            Title = "Paste a List",
            Content = panel,
            PrimaryButtonText = "Add",
            CloseButtonText = "Cancel",
            IsPrimaryButtonEnabled = false,
            XamlRoot = xamlRoot,
        };

        List<MyFrequency> found = [];
        void Refresh()
        {
            // A line with its own group keeps it.
            var listName = listNameBox.Text.Trim();
            var lines = MyFrequencyParser.Parse(input.Text)
                .Select(l => l.Frequency is { Group.Length: 0 } f ? l with { Frequency = f with { Group = listName } } : l).ToList();
            found = lines.Where(l => l.Frequency is not null).Select(l => l.Frequency!).ToList();
            var skipped = lines.Count - found.Count;
            summary.Text = lines.Count == 0 ? "What will be added shows here."
                : $"{found.Count} to add" + (skipped > 0 ? $", {skipped} line(s) left out" : "") + ". NFM shows as Auto, which is how the scanner sets it.";
            preview.Text = string.Join("\n", lines.Select(l => l.Frequency is { } f
                ? $"{MHz(f.FrequencyHz),-11}{f.Name,-18}{Mode(f.Modulation),-6}{f.Group}{(l.Remark is null ? "" : $"  ({l.Remark})")}"
                : $"Left out: {l.Text}  ({l.Problem})"));
            dialog.PrimaryButtonText = found.Count > 1 ? $"Add {found.Count}" : "Add";
            dialog.IsPrimaryButtonEnabled = found.Count > 0;
        }
        input.TextChanged += (_, _) => Refresh();
        listNameBox.TextChanged += (_, _) => Refresh();
        Refresh();

        return await dialog.ShowAsync() == ContentDialogResult.Primary ? found : null;
    }

    private static string MHz(long hz) => (hz / 1_000_000m).ToString("0.000###", CultureInfo.InvariantCulture);
    private static string Mode(Bc125Modulation m) => m is Bc125Modulation.Am or Bc125Modulation.Fm ? m.ToString().ToUpperInvariant() : "Auto";
    private static SolidColorBrush Brush(byte r, byte g, byte b) => new(ColorHelper.FromArgb(255, r, g, b));
}
