using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>One screen shown the first time the app is opened. It never touches the radio itself - it only
/// takes the user to the right page.</summary>
public static class WelcomeDialog
{
    /// <returns>True to go to the AnyTone 878 page, false to start with an empty codeplug.</returns>
    public static async Task<bool> ShowAsync(XamlRoot xamlRoot)
    {
        var panel = new StackPanel { Spacing = 10, MaxWidth = 460 };
        panel.Children.Add(Paragraph("This app sets up the AnyTone AT-D878UVII (Mark II). It reads and writes that radio in full."));

        panel.Children.Add(Heading("Do you have any of these as well?"));
        panel.Children.Add(Paragraph("Tick the ones you own to add their pages to the menu. You can change this later in Settings."));
        panel.Children.Add(MyRadiosPicker.Build());

        panel.Children.Add(Heading("Where are you?"));
        panel.Children.Add(Paragraph("Your locator lets the app find repeaters near you. It stays on this PC, and you can leave it blank."));
        var locatorBox = new TextBox { PlaceholderText = "e.g. IO91WM", CharacterCasing = CharacterCasing.Upper, MaxLength = 6, Width = 150, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(locatorBox, "Your locator");
        panel.Children.Add(locatorBox);

        panel.Children.Add(Heading("Where would you like to start?"));
        panel.Children.Add(Paragraph("If your 878 is already set up, read it first, so the app starts from what you have. Reading doesn't change the radio."));

        var dialog = new ContentDialog
        {
            Title = "Welcome to HamNetProgrammer",
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            PrimaryButtonText = "Read My 878",
            CloseButtonText = "Start From Scratch",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot,
        };
        var result = await dialog.ShowAsync();
        AddRepeatersDialog.RememberLocator(locatorBox.Text);
        return result == ContentDialogResult.Primary;
    }

    private static TextBlock Paragraph(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13 };

    private static TextBlock Heading(string text) => new()
    {
        Text = text,
        FontWeight = FontWeights.SemiBold,
        Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 0xe0, 0x92, 0x4a)),
        Margin = new Thickness(0, 6, 0, 0),
    };
}
