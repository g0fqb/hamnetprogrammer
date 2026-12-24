using System.Collections.ObjectModel;
using System.IO.Ports;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HamNetProgrammer.Desktop.Utils;

/// <summary>
/// Keeps a COM port drop-down up to date while its page is showing, so a radio switched on after the
/// app was started turns up without pressing Refresh. A port that has just appeared is selected,
/// unless a radio is already connected.
/// </summary>
public sealed class PortListWatcher
{
    // A radio restarting itself drops off USB for 10-25 seconds. Taking the selected port away for
    // that would look like, and be treated as, a disconnection.
    private static readonly TimeSpan SelectedPortGrace = TimeSpan.FromSeconds(30);

    private readonly ComboBox _comboBox;
    private readonly Func<bool> _isBusy;
    private readonly Func<bool> _isConnected;
    private readonly ObservableCollection<string> _ports = [];
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private DateTime? _selectedMissingSince;
    private string? _lostPort;

    public PortListWatcher(Page page, ComboBox comboBox, Func<bool> isBusy, Func<bool> isConnected)
    {
        _comboBox = comboBox;
        _isBusy = isBusy;
        _isConnected = isConnected;
        _comboBox.ItemsSource = _ports;
        _timer.Tick += (_, _) =>
        {
            // Not while it's open: the list would move under the mouse.
            if (!_isBusy() && !_comboBox.IsDropDownOpen) Update(selectNewPort: true);
        };
        page.Loaded += (_, _) => _timer.Start();
        page.Unloaded += (_, _) => _timer.Stop();
    }

    /// <summary>Brings the list up to date now. Selects <paramref name="preferredPort"/>, or the
    /// first port, if nothing is selected.</summary>
    public void Refresh(string? preferredPort = null)
    {
        Update(selectNewPort: false);
        if (_comboBox.SelectedItem is not null || _ports.Count == 0) return;
        _comboBox.SelectedItem = preferredPort is not null && _ports.Contains(preferredPort) ? preferredPort : _ports[0];
    }

    // Changes the list item by item, because replacing it clears the selection, which the pages
    // take to mean the user has switched ports.
    private void Update(bool selectNewPort)
    {
        var current = SerialPort.GetPortNames().Distinct().ToList();

        var selected = _comboBox.SelectedItem as string;
        if (selected is null || current.Contains(selected))
        {
            _selectedMissingSince = null;
        }
        else
        {
            _selectedMissingSince ??= DateTime.UtcNow;
            if (DateTime.UtcNow - _selectedMissingSince < SelectedPortGrace) current.Add(selected);
            else _lostPort = selected;
        }

        foreach (var gone in _ports.Except(current).ToList()) _ports.Remove(gone);
        var added = current.Except(_ports).ToList();
        foreach (var port in added)
        {
            // By number, or COM13 would come before COM2.
            var position = _ports.TakeWhile(p => Number(p) < Number(port)).Count();
            _ports.Insert(position, port);
        }

        if (!selectNewPort || added.Count == 0 || _isConnected()) return;
        if (_lostPort is not null && added.Contains(_lostPort)) _comboBox.SelectedItem = _lostPort;
        else if (added.Count == 1) _comboBox.SelectedItem = added[0];
    }

    private static int Number(string port) => port.Length > 3 && int.TryParse(port.AsSpan(3), out var n) ? n : int.MaxValue;
}
