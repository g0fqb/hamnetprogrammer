using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>Popup titles with a symbol. The symbol needs its own FontIcon: the title's letter font
/// doesn't have it, and shows an empty box that looks like a tick box.</summary>
public static class DialogTitle
{
    public static StackPanel Warning(string text)
    {
        var icon = new FontIcon
        {
            Glyph = Glyphs.IconWarning,
            FontSize = 20,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(0xFF, 0xFF, 0xB7, 0x4D)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        panel.Children.Add(icon);
        panel.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        AutomationProperties.SetName(panel, "Warning: " + text);
        return panel;
    }
}
