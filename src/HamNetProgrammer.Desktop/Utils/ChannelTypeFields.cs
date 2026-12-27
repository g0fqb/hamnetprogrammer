using System.Globalization;
using HamNetProgrammer.Core.Radios.AnyTone;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>The Analogue/Digital choice at the top of the channel windows, with the fields only an
/// analogue channel uses. Fields that don't apply to the chosen type are hidden.</summary>
public sealed class ChannelTypeFields
{
    private readonly RadioButton _analogue, _digital;
    private readonly ComboBox _bandwidth, _toneMode, _tone, _rxTone, _dcs, _rxDcs;

    public FrameworkElement TypeRow { get; }
    public StackPanel AnaloguePanel { get; } = new() { Spacing = 8 };
    public event Action? Changed;

    public bool IsAnalogue => _analogue.IsChecked == true;
    public string Mode => IsAnalogue ? "Analog" : "Digital";
    public string Bandwidth => (string)_bandwidth.SelectedItem;
    public string ToneMode => (string)_toneMode.SelectedItem;
    public double? Tone => Number(Chosen(_tone));
    public double? RxTone => Number(Chosen(_rxTone));
    public string? Dcs => Chosen(_dcs);
    public string? RxDcs => Chosen(_rxDcs);

    public ChannelTypeFields(string mode, string? bandwidth, string? toneMode, double? tone, double? rxTone, string? dcs, string? rxDcs)
    {
        var isAnalogue = mode.StartsWith("Analog", StringComparison.OrdinalIgnoreCase);
        _analogue = new RadioButton { Content = "Analogue (FM)", GroupName = "ChannelType", IsChecked = isAnalogue };
        _digital = new RadioButton { Content = "Digital (DMR)", GroupName = "ChannelType", IsChecked = !isAnalogue };
        var choice = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        choice.Children.Add(_analogue);
        choice.Children.Add(_digital);
        TypeRow = FormField.Row("Type", choice, "Analogue for ordinary FM, such as S20 or an FM repeater. Digital for DMR hotspots and repeaters.");

        // Stored as "25 kHz", or "25K" by versions before 0.4.5.
        _bandwidth = FormField.ClosedCombo(["12.5 kHz", "25 kHz"], bandwidth?.StartsWith("25") == true ? "25 kHz" : "12.5 kHz");
        _toneMode = FormField.ClosedCombo(["Off", "CTCSS", "DCS"], toneMode);
        // Imported channels can carry a leftover tone with the mode off; don't offer it as if it were chosen.
        var ctcss = ToneMode == "CTCSS";
        var isDcs = ToneMode == "DCS";
        var tones = CtcssTones.StandardTonesHz.Select(Format).ToList();
        _tone = PickOne(tones, ctcss && tone is { } t ? Format(t) : null);
        _rxTone = PickOne(tones, ctcss && rxTone is { } r ? Format(r) : null);
        _dcs = PickOne(DcsCodes.StandardCodes, isDcs ? dcs : null);
        _rxDcs = PickOne(DcsCodes.StandardCodes, isDcs ? rxDcs : null);

        var toneRow = FormField.Row("CTCSS Tone (Hz)", _tone, "The tone sent when you transmit. Most UK FM repeaters need one to open.");
        var rxToneRow = FormField.Row("Receive Tone (Hz)", _rxTone, "Leave at (none) to hear everything. If set, you only hear signals carrying this tone.");
        var dcsRow = FormField.Row("DCS Code", _dcs, "Not yet written to the radio - recorded here for future use.");
        var rxDcsRow = FormField.Row("Receive DCS Code", _rxDcs, "Not yet written to the radio - recorded here for future use.");
        AnaloguePanel.Children.Add(FormField.Row("Bandwidth", _bandwidth, "12.5 kHz (narrow) or 25 kHz (wide)."));
        AnaloguePanel.Children.Add(FormField.Row("Tone", _toneMode, "Off for simplex channels such as S20. CTCSS for most FM repeaters."));
        foreach (var row in new[] { toneRow, rxToneRow, dcsRow, rxDcsRow }) AnaloguePanel.Children.Add(row);

        void Update()
        {
            AnaloguePanel.Visibility = Show(IsAnalogue);
            toneRow.Visibility = rxToneRow.Visibility = Show(ToneMode == "CTCSS");
            dcsRow.Visibility = rxDcsRow.Visibility = Show(ToneMode == "DCS");
        }
        _toneMode.SelectionChanged += (_, _) => { Update(); Changed?.Invoke(); };
        _tone.SelectionChanged += (_, _) => Changed?.Invoke();
        _analogue.Checked += (_, _) => { Update(); Changed?.Invoke(); };
        _digital.Checked += (_, _) => { Update(); Changed?.Invoke(); };
        Update();
    }

    /// <summary>What's wrong with the analogue settings, in words for the user, or null.</summary>
    public string? Problem()
    {
        if (!IsAnalogue || ToneMode != "CTCSS") return null;
        if (Tone is null && RxTone is null) return "Choose a CTCSS tone, or set Tone to Off.";
        return IsStandard(Tone) && IsStandard(RxTone) ? null : "Choose the CTCSS tone from the list, such as 71.9.";
    }

    public static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>How far transmit is from receive, such as "-0.600", or null if they're the same.</summary>
    public static string? Shift(double rxMhz, double txMhz) => Math.Abs(txMhz - rxMhz) < 0.000005 ? null
        : (txMhz - rxMhz).ToString("+0.000##;-0.000##", CultureInfo.CurrentCulture);

    /// <summary>A line under the transmit frequency saying how far it is from the receive one.</summary>
    public static FrameworkElement ShiftRow(TextBox rxMhz, TextBox txMhz)
    {
        var text = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        void Update() => text.Text = Number(rxMhz.Text) is not { } rx || Number(txMhz.Text) is not { } tx ? "-"
            : Shift(rx, tx) is { } shift ? shift + " MHz" : "None (transmits on the receive frequency)";
        rxMhz.TextChanged += (_, _) => Update();
        txMhz.TextChanged += (_, _) => Update();
        Update();
        var row = FormField.Row("Shift", text, "How far the transmit frequency is from the receive one. Worked out from the two boxes above, so change those to change it.");
        // Announce the value itself, not just the label.
        text.ClearValue(Microsoft.UI.Xaml.Automation.AutomationProperties.NameProperty);
        return row;
    }

    private const string None = "(none)";

    // A plain list: a box that can be typed in lost its starting value while hidden, and showed it blank.
    private static ComboBox PickOne(IEnumerable<string> options, string? current)
    {
        List<string> all = [None, .. options];
        if (!string.IsNullOrWhiteSpace(current) && !all.Contains(current.Trim())) all.Add(current.Trim());
        return FormField.ClosedCombo(all, current?.Trim());
    }

    private static string? Chosen(ComboBox box) => box.SelectedItem is string s && s != None ? s : null;
    private static bool IsStandard(double? hz) => hz is null || CtcssTones.IndexForTone(hz) != CtcssTones.CustomIndex;
    private static string Format(double hz) => hz.ToString("F1", CultureInfo.CurrentCulture);
    private static double? Number(string? text) => double.TryParse(text, out var v) ? v : null;
}
