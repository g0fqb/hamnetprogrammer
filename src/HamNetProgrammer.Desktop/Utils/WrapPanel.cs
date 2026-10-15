using System;
using Windows.Foundation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HamNetProgrammer.Desktop.Utils;

/// Left-to-right panel that wraps onto a new line when a child won't fit, instead of running
/// off the edge. WinUI3 has no built-in WrapPanel, and a horizontal StackPanel inside a fixed
/// 220px list column silently clipped its last buttons (e.g. "Delete Multiple...", "Manage
/// Radios...") at every window size - there was no hint those buttons existed at all.
public sealed class WrapPanel : Panel
{
    public double Spacing { get; set; } = 6;
    public double LineSpacing { get; set; } = 6;

    protected override Size MeasureOverride(Size availableSize)
    {
        double maxWidth = availableSize.Width;
        double x = 0, y = 0, lineHeight = 0, widest = 0;
        foreach (var child in Children)
        {
            child.Measure(new Size(maxWidth, double.PositiveInfinity));
            var d = child.DesiredSize;
            if (x > 0 && x + d.Width > maxWidth)
            {
                y += lineHeight + LineSpacing;
                x = 0;
                lineHeight = 0;
            }
            x += d.Width + Spacing;
            widest = Math.Max(widest, x - Spacing);
            lineHeight = Math.Max(lineHeight, d.Height);
        }
        return new Size(double.IsInfinity(maxWidth) ? widest : Math.Min(widest, maxWidth), y + lineHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0, y = 0, lineHeight = 0;
        foreach (var child in Children)
        {
            var d = child.DesiredSize;
            if (x > 0 && x + d.Width > finalSize.Width)
            {
                y += lineHeight + LineSpacing;
                x = 0;
                lineHeight = 0;
            }
            child.Arrange(new Rect(x, y, d.Width, d.Height));
            x += d.Width + Spacing;
            lineHeight = Math.Max(lineHeight, d.Height);
        }
        return finalSize;
    }
}
