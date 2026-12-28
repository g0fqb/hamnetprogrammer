using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using HamNetProgrammer.Core.Online;
using HamNetProgrammer.Desktop.Utils;
using HamNetProgrammer.Desktop.Views;
using Windows.System;

namespace HamNetProgrammer.Desktop;

public class AppShell : Window
{
    private static readonly SolidColorBrush NotConnectedBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x5a, 0x65, 0x70));
    private static readonly SolidColorBrush ConnectedBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0x4c, 0xaf, 0x50));
    private static readonly SolidColorBrush SettlingBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0xff, 0xb7, 0x4d));

    // Smallest page area the pages were laid out for (Zones' list column + channel table is the
    // widest); below this the page scrolls rather than squeezing. Fits a 1024x768 screen with
    // the menu collapsed to icons.
    private const double MinPageWidth = 940;
    private const double MinPageHeight = 600;

    // The AnyTone page shares its height out and scrolls inside itself, so it can go much shorter
    // without its progress panel ending up below the edge of the window.
    private const double MinRadioPageHeight = 400;

    private readonly Frame _contentFrame;
    private readonly NavigationView _navView;
    private readonly Grid _rootGrid;
    private readonly Ellipse _connectionDot;
    private readonly TextBlock _connectionStatusText;
    private readonly Microsoft.UI.Dispatching.DispatcherQueue _uiQueue;
    private readonly InfoBar _updateBar;
    private string? _updateDownloadUrl;

    /// <summary>The single running AppShell instance, so any page can reach the global connection
    /// indicator without a full navigation/DI service just for this. Set once in the constructor -
    /// this app only ever creates one AppShell (see App.xaml.cs). Named ActiveInstance rather than
    /// Current to avoid silently shadowing WinUI's own Window.Current.</summary>
    public static AppShell? ActiveInstance { get; private set; }

    public Frame ContentFrame => _contentFrame;

    public AppShell()
    {
        ActiveInstance = this;
        Title = "HamNetProgrammer";
        // A fixed 1200x800 could still be taller than a smaller/lower-res screen's usable work
        // area, cropping the Radio page's cards (especially now there's more content since the
        // High-Level/Low-Level grouping) below the visible window with no obvious hint that
        // resizing - or scrolling inside that panel - would reveal the rest. Maximizing instead
        // adapts to whatever screen is actually available, so there's no fixed size to get wrong.
        this.AppWindow.Resize(new Windows.Graphics.SizeInt32(1200, 800));
        if (this.AppWindow.Presenter is OverlappedPresenter presenter)
            presenter.Maximize();
        AppIcon.Apply(this);
        this.AppWindow.Closing += OnClosing;

        _uiQueue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();

        _rootGrid = new Grid
        {
            RowDefinitions = { new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }, new RowDefinition { Height = GridLength.Auto } }
        };

        _navView = new NavigationView
        {
            IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed,
            IsPaneToggleButtonVisible = true,
            // Auto: full menu on wide windows, icons only below 1280px so a low-res screen
            // (e.g. a 1024x768 VM) doesn't lose 200px of page to the menu. The default 1008px
            // threshold left the full menu showing at 1024 and cut off the right of most pages.
            PaneDisplayMode = NavigationViewPaneDisplayMode.Auto,
            ExpandedModeThresholdWidth = 1280,
            IsSettingsVisible = false,
            OpenPaneLength = 200,
            Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x10, 0x16, 0x1d)),
        };
        _navView.Resources["NavigationViewDefaultPaneBackground"] = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x1a, 0x23, 0x2c));

        // Icon glyphs use \u escapes (Segoe Fluent Icons PUA codepoints) rather than literal
        // characters - literal Unicode in source files has shown real double-encoding corruption
        // risk in this environment (confirmed the hard way while writing this file).
        var menuItems = new List<NavigationViewItem>
        {
            CreateNavItem("Zones", Glyphs.IconZones, "zones"),
            CreateNavItem("Channels", Glyphs.IconChannels, "channels"),
            CreateNavItem("Scan Lists", Glyphs.IconScanLists, "scanlists"),
            CreateNavItem("Group Lists", Glyphs.IconGroupLists, "grouplists"),
            CreateNavItem("Roaming", Glyphs.IconRoaming, "roaming"),
            CreateNavItem("Contacts", Glyphs.IconMail, "contacts"),
            CreateNavItem("Radio IDs", Glyphs.IconRadioId, "radioids"),
            CreateNavItem("Health Check", Glyphs.IconHealthCheck, "healthcheck"),
            CreateNavItem("Lists", Glyphs.IconCheck, "lists"),
            CreateNavItem("AnyTone 878", Glyphs.IconRadio, "radio"),
            CreateNavItem("Scanner", Glyphs.IconScanner, "scanner"),
            CreateNavItem("MD-380", Glyphs.IconRadio, "md380"),
            CreateNavItem("ATS-Mini", Glyphs.IconRadio, "atsmini"),
            CreateNavItem("RT-950 Pro", Glyphs.IconRadio, "ferrite"),
            CreateNavItem("Settings", Glyphs.IconSettings, "settings"),
            CreateNavItem("Help", Glyphs.IconHelp, "help"),
        };
        foreach (var item in menuItems)
            _navView.MenuItems.Add(item);
        ShowRadioPages(MyRadios.Load());

        _contentFrame = new Frame();

        // Small screens (e.g. a VMware guest at 1024x768): maximizing alone isn't enough - pages
        // laid out for a desktop monitor got squeezed until buttons and form fields were cut off,
        // with nothing to scroll. Give the page a minimum size and let the whole page scroll when
        // the window is smaller than that. The frame is sized to the viewport otherwise, so
        // pages' own lists still fill the window and scroll internally as before.
        var pageScroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Auto,
            VerticalScrollMode = ScrollMode.Auto,
            Content = _contentFrame,
        };
        void SizePage()
        {
            _contentFrame.Width = Math.Max(pageScroller.ActualWidth, MinPageWidth);
            _contentFrame.Height = Math.Max(pageScroller.ActualHeight, _contentFrame.Content is RadioPage ? MinRadioPageHeight : MinPageHeight);
        }
        pageScroller.SizeChanged += (_, _) => SizePage();
        _contentFrame.Navigated += (_, _) => SizePage();

        var contentWrapper = new Grid();
        contentWrapper.Children.Add(pageScroller);

        var topRightButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 6, 10, 0),
        };
        topRightButtons.Children.Add(BuildFollowUsButton());
        topRightButtons.Children.Add(BuildSupportButton());
        contentWrapper.Children.Add(topRightButtons);

        // Nag banner, not a forced update - the backend keeps its API backwards compatible across
        // releases specifically so older clients keep working while people update at their own
        // pace (same reasoning as PacketCluster's own AppShell, which this mirrors exactly).
        var updateActionButton = new Button { Content = "Download" };
        updateActionButton.Click += async (_, _) =>
        {
            if (!string.IsNullOrEmpty(_updateDownloadUrl))
                await Launcher.LaunchUriAsync(new Uri(_updateDownloadUrl));
        };
        _updateBar = new InfoBar
        {
            Severity = InfoBarSeverity.Informational,
            Title = "Update available",
            IsOpen = false,
            IsClosable = true,
            ActionButton = updateActionButton,
            VerticalAlignment = VerticalAlignment.Top,
        };
        contentWrapper.Children.Add(_updateBar);

        _navView.Content = contentWrapper;
        _navView.ItemInvoked += OnNavItemInvoked;

        // Shows which radio (if any) is currently connected and on which port - not a generic
        // "Ready"/idle placeholder (the previous text here was never actually updated by anything
        // in the app, which is exactly why it was confusing). Persists across page navigation
        // since it lives in the shell, not a page - RadioPage calls SetConnectionStatus whenever
        // it identifies a device. Useful given a user may have more than one radio to choose
        // between (this app only tracks one active connection at a time, matching RadioPage).
        _connectionDot = new Ellipse { Width = 8, Height = 8, Fill = NotConnectedBrush, VerticalAlignment = VerticalAlignment.Center };
        _connectionStatusText = new TextBlock
        {
            FontSize = 11,
            Foreground = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x88, 0x96, 0xa0)),
            FontFamily = new FontFamily("Consolas"),
            VerticalAlignment = VerticalAlignment.Center,
            Text = "Not connected.",
        };
        var statusBarContent = new Grid();
        var leftPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        leftPanel.Children.Add(_connectionDot);
        leftPanel.Children.Add(_connectionStatusText);
        statusBarContent.Children.Add(leftPanel);

        // Answers "am I running the build I think I am" without having to check file timestamps -
        // shows the app's own version plus when THIS running instance's assembly was actually
        // compiled, so a stale shortcut (or a rebuild you haven't relaunched into yet) is obvious
        // at a glance rather than something to guess at.
        var version = typeof(AppShell).Assembly.GetName().Version?.ToString(3) ?? "dev";
        var builtAt = System.IO.File.GetLastWriteTime(typeof(AppShell).Assembly.Location);
        var versionText = new TextBlock
        {
            FontSize = 11,
            Foreground = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x5a, 0x65, 0x70)),
            FontFamily = new FontFamily("Consolas"),
            HorizontalAlignment = HorizontalAlignment.Right,
            Text = $"v{version} - built {builtAt:yyyy-MM-dd HH:mm}",
        };
        statusBarContent.Children.Add(versionText);

        var statusBar = new Border
        {
            Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x1a, 0x23, 0x2c)),
            Padding = new Thickness(12, 4, 12, 4),
            Child = statusBarContent,
        };
        Grid.SetRow(statusBar, 1);

        Grid.SetRow(_navView, 0);
        _rootGrid.Children.Add(_navView);
        _rootGrid.Children.Add(statusBar);

        this.Content = _rootGrid;

        _ = CheckForUpdateAsync();
    }

    // Unauthenticated, no radio/hardware involved - safe to call unconditionally at startup.
    private async Task CheckForUpdateAsync()
    {
        try
        {
            var info = await AppVersionCheck.GetLatestAsync();
            if (info is null) return;

            var current = typeof(AppShell).Assembly.GetName().Version;
            if (current is null || !Version.TryParse(info.LatestVersion, out var latest)) return;
            if (latest <= current) return;

            _updateDownloadUrl = info.DownloadUrl;
            _uiQueue.TryEnqueue(() =>
            {
                _updateBar.Message = string.IsNullOrEmpty(info.DownloadUrl)
                    ? $"Version {info.LatestVersion} is available - see github.com/g0fqb/hamnetprogrammer for the download."
                    : $"Version {info.LatestVersion} is available.";
                _updateBar.IsOpen = true;
            });
        }
        catch { }
    }

    private bool _closeAnyway;

    // Stopping part-way through a write can leave a radio half programmed.
    private async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_closeAnyway || RadioActivity.Current is not { } radio) return;
        args.Cancel = true;
        try
        {
            var choice = await new ContentDialog
            {
                Title = $"The {radio} is still being read or written",
                Content = new TextBlock { Text = "Closing now could leave it half programmed. It's best to wait until it finishes.", TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = "Close Anyway",
                CloseButtonText = "Keep Waiting",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = _rootGrid.XamlRoot,
            }.ShowAsync();
            if (choice != ContentDialogResult.Primary) return;
            _closeAnyway = true;
            Close();
        }
        catch (System.Runtime.InteropServices.COMException) { } // another message is already showing; the app stays open
    }

    public void SetConnectionStatus(string radio, bool connected, string text) => _uiQueue.TryEnqueue(() =>
    {
        // More than one can be connected, so one going away mustn't hide another that's still there.
        if (connected) _connectedRadios[radio] = text; else _connectedRadios.Remove(radio);
        _connectionDot.Fill = _connectedRadios.Count > 0 ? ConnectedBrush : NotConnectedBrush;
        _connectionStatusText.Text = _connectedRadios.Count > 0 ? string.Join("   |   ", _connectedRadios.Values) : text;
    });

    private readonly SortedDictionary<string, string> _connectedRadios = [];

    /// <summary>A radio was confirmed but is currently mid drop-off/re-enumerate after its session
    /// ended - neither the green "connected" nor grey "not connected" state is accurate here.</summary>
    public void SetSettlingStatus(string text) => _uiQueue.TryEnqueue(() =>
    {
        _connectionDot.Fill = SettlingBrush;
        _connectionStatusText.Text = text;
    });

    private static UIElement BuildSupportButton()
    {
        var amber = Microsoft.UI.ColorHelper.FromArgb(255, 0xff, 0xb7, 0x4d);
        var btn = new Button
        {
            Content = Glyphs.Heart + " Support",
            Padding = new Thickness(10, 4, 10, 4),
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = new SolidColorBrush(amber),
            Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(40, 0xff, 0xb7, 0x4d)),
            BorderBrush = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(100, 0xff, 0xb7, 0x4d)),
            CornerRadius = new CornerRadius(14),
        };
        ToolTipService.SetToolTip(btn, "Opens PayPal in your browser");
        btn.Click += async (_, _) => await Launcher.LaunchUriAsync(
            new Uri("https://www.paypal.com/donate?business=g0fqb%40g0fqb.org&currency_code=GBP&item_name=HamNetProgrammer"));
        return btn;
    }

    // Cross-promotes the other tools in the "Ham Net" stable (PacketCluster/Ham Net Global,
    // SOARC Globe, etc.) via a shared Facebook group where the user posts updates on each -
    // deliberately just a link/icon, not full marketing copy, since this is a low-key "by the
    // way", not the app's main pitch.
    private static UIElement BuildFollowUsButton()
    {
        var btn = new Button
        {
            // The icon needs its own FontIcon: in plain button text the letter font has no such symbol
            // and it shows as an empty box.
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    new FontIcon { Glyph = Glyphs.IconPeople, FontSize = 12 },
                    new TextBlock { Text = "Follow us on Facebook" },
                },
            },
            Padding = new Thickness(10, 4, 10, 4),
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x6b, 0xb0, 0xb8)),
            Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(40, 0x6b, 0xb0, 0xb8)),
            BorderBrush = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(100, 0x6b, 0xb0, 0xb8)),
            CornerRadius = new CornerRadius(14),
            IsHitTestVisible = true,
        };
        btn.Click += async (_, _) =>
        {
            await Launcher.LaunchUriAsync(new Uri("https://www.facebook.com/groups/1835944906597806"));
        };
        return btn;
    }


    private NavigationViewItem CreateNavItem(string content, string glyph, string tag) => new()
    {
        Content = content,
        Tag = tag,
        Icon = new FontIcon { Glyph = glyph },
    };

    /// <summary>Shows the menu entries for these radios and hides the other extra radios' ones.</summary>
    public void ShowRadioPages(IReadOnlySet<string> shown)
    {
        foreach (var item in _navView.MenuItems.OfType<NavigationViewItem>())
            if (item.Tag is string tag && MyRadios.All.Any(r => r.Tag == tag))
                item.Visibility = shown.Contains(tag) ? Visibility.Visible : Visibility.Collapsed;
    }

    public void ShowMain()
    {
        _contentFrame.Navigate(typeof(ZonesPage));
        if (!MyRadios.IsFirstRun) return;
        if (_rootGrid.IsLoaded) _ = ShowWelcomeAsync();
        else _rootGrid.Loaded += OnLoadedShowWelcome;
    }

    private void OnLoadedShowWelcome(object sender, RoutedEventArgs e)
    {
        _rootGrid.Loaded -= OnLoadedShowWelcome;
        _ = ShowWelcomeAsync();
    }

    private async Task ShowWelcomeAsync()
    {
        try
        {
            if (!await WelcomeDialog.ShowAsync(_rootGrid.XamlRoot)) return;
            _navView.SelectedItem = _navView.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is "radio");
            NavigateTo("radio");
        }
        catch (Exception ex) { App.LogPublic($"Welcome screen failed:\n{ex}"); }
    }

    private void OnNavItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer is NavigationViewItem item && item.Tag is string tag)
            NavigateTo(tag);
    }

    private void NavigateTo(string tag)
    {
        switch (tag)
        {
            case "zones":
                _contentFrame.Navigate(typeof(ZonesPage));
                break;
            case "channels":
                _contentFrame.Navigate(typeof(ChannelsPage));
                break;
            case "scanlists":
                _contentFrame.Navigate(typeof(ScanListsPage));
                break;
            case "grouplists":
                _contentFrame.Navigate(typeof(GroupListsPage));
                break;
            case "roaming":
                _contentFrame.Navigate(typeof(RoamingZonesPage));
                break;
            case "contacts":
                _contentFrame.Navigate(typeof(ContactsPage));
                break;
            case "radioids":
                _contentFrame.Navigate(typeof(RadioIdsPage));
                break;
            case "healthcheck":
                _contentFrame.Navigate(typeof(HealthCheckPage));
                break;
            case "lists":
                _contentFrame.Navigate(typeof(ListsPage));
                break;
            case "radio":
                _contentFrame.Navigate(typeof(RadioPage));
                break;
            case "scanner":
                _contentFrame.Navigate(typeof(ScannerPage));
                break;
            case "md380":
                _contentFrame.Navigate(typeof(Md380Page));
                break;
            case "atsmini":
                _contentFrame.Navigate(typeof(AtsMiniPage));
                break;
            case "ferrite":
                _contentFrame.Navigate(typeof(FerritePage));
                break;
            case "settings":
                _contentFrame.Navigate(typeof(RadioSettingsPage));
                break;
            case "help":
                _contentFrame.Navigate(typeof(HelpPage));
                break;
        }
    }
}
