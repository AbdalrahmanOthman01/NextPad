using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Threading;
using Microsoft.Win32;
using NextPad.Core.Localization;
using NextPad.Core.Models;
using NextPad.Core.Protocol;
using NextPad.Core.Services;
using NextPad.Core.Updates;
using NextPad.Host.Services;

namespace NextPad.Host.UI;

public partial class MainWindow : Window
{
    private readonly JsonStore<AppSettings> _settingsStore;
    private readonly AppSettings _settings;
    private readonly VirtualDisplayService _displayService;
    private readonly TelemetryTracker _telemetry;
    private readonly ScreenCaptureService _captureService;
    private readonly InputInjectionService _inputService;
    private readonly AdbBridgeService _adbService;
    private readonly TransportServerService _transportServer;
    private readonly UpdateService _updateService;
    private readonly IddCxInstallerService _iddCxInstaller;
    private readonly DispatcherTimer _uiTimer;
    private readonly DispatcherTimer _usbTimer;
    private AnnotationOverlayWindow? _overlayWindow;
    private bool _isInitializing = true;
    private bool _isInstallingIddCx;
    private bool _isFullDisplay;
    private WindowState _prevWindowState = WindowState.Normal;
    private TelemetryReportMessage? _lastClientTelemetry;
    private ReleaseHistoryEntry? _pendingUpdateRelease;
    private NotifyIcon? _trayIcon;
    private ToolStripMenuItem? _trayStatusItem;
    private ToolStripMenuItem? _trayToggleHostItem;
    private bool _allowExplicitExit;
    private bool _cleanupDone;
    private bool _trayHintShown;
    private bool _servicesInitialized;
    private readonly bool _startMinimized;

    private sealed record UpdateHistoryViewItem(string Header, string Notes);

    public MainWindow(bool startMinimized = false)
    {
        _startMinimized = startMinimized;
        InitializeComponent();

        var appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "NextPad");
        _settingsStore = new JsonStore<AppSettings>(Path.Combine(appDataDir, "settings.json"));
        _settings = _settingsStore.Load();

        _displayService = new VirtualDisplayService();
        _telemetry = new TelemetryTracker();
        _captureService = new ScreenCaptureService(_displayService, _telemetry);
        _inputService = new InputInjectionService(_displayService);
        _adbService = new AdbBridgeService(AppendLog);
        _updateService = new UpdateService(appDataDir, AppendLog);
        _iddCxInstaller = new IddCxInstallerService(AppendLog);
        _transportServer = new TransportServerService(
            _settings,
            SaveSettings,
            _displayService,
            _iddCxInstaller,
            _captureService,
            _inputService,
            _telemetry,
            AppendLog);

        _transportServer.ClientConnectionChanged += OnClientConnectionChanged;
        _transportServer.ControlCommandReceived += OnControlCommandReceived;
        _transportServer.ClientTelemetryReceived += t => _lastClientTelemetry = t;
        _transportServer.DisplayModeChanged += OnRemoteDisplayModeChanged;

        InitializeControlsFromSettings();
        ApplyLocalization();
        App.ApplyAppearance(_settings, this);
        UpdateAccentSwatchSelection();
        SetActiveNavButton("Home");
        InitializeTrayIcon();

        SourceInitialized += (_, _) => App.ApplyAppearance(_settings, this);

        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _uiTimer.Tick += (_, _) => UpdateTelemetryUi();
        _uiTimer.Start();

        _usbTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _usbTimer.Tick += async (_, _) => await ScanUsbDevicesAsync();
        _usbTimer.Start();

        // Start host background services immediately so --minimized works without showing the window
        InitializeHostServices();

        Loaded += (_, _) =>
        {
            if (!_settings.OnboardingCompleted && !_startMinimized)
                OnboardingOverlay.Visibility = Visibility.Visible;
        };

        Closing += (_, e) =>
        {
            if (!_allowExplicitExit && _settings.RunInBackgroundOnClose)
            {
                e.Cancel = true;
                MinimizeToTray();
                return;
            }

            ShutdownAndCleanup();
        };

        _isInitializing = false;
    }

    private void InitializeHostServices()
    {
        if (_servicesInitialized) return;
        _servicesInitialized = true;

        _updateService.CleanupStaleBackup();
        _transportServer.Start();
        PairingPinValue.Text = _transportServer.CurrentPin;
        UpdateHostEndpoints();
        RefreshMonitors();
        RefreshDriverStatus();
        RefreshTrustedDevicesList();
        RefreshControlDeckList();
        RenderUpdateHistory(_updateService.LoadCachedHistory());
        _ = ScanUsbDevicesAsync();

        if (_settings.AutoCheckUpdates)
            _ = CheckForUpdatesAsync(silentIfUpToDate: true);
        _ = EnsureIddCxDriverOnStartupAsync();
    }

    private void InitializeTrayIcon()
    {
        var menu = new ContextMenuStrip();
        var openItem = new ToolStripMenuItem("Open NEXTPAD", null, (_, _) => Dispatcher.Invoke(RestoreFromTray));
        openItem.Font = new Font(openItem.Font, System.Drawing.FontStyle.Bold);

        _trayStatusItem = new ToolStripMenuItem("Status: Waiting for Device") { Enabled = false };
        _trayToggleHostItem = new ToolStripMenuItem("Stop Host", null, (_, _) => Dispatcher.Invoke(() => HostToggleButton_Click(this, new RoutedEventArgs())));
        var overlayItem = new ToolStripMenuItem("Toggle Annotation Overlay", null, (_, _) => Dispatcher.Invoke(() => ToggleOverlayBtn_Click(this, new RoutedEventArgs())));
        var exitItem = new ToolStripMenuItem("Exit NEXTPAD", null, (_, _) => Dispatcher.Invoke(() => ExitApplicationExplicitly()));

        menu.Items.Add(openItem);
        menu.Items.Add(_trayStatusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_trayToggleHostItem);
        menu.Items.Add(overlayItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new NotifyIcon
        {
            Icon = CreateNextPadTrayIcon(),
            Text = "NEXTPAD — Running in Background",
            Visible = true,
            ContextMenuStrip = menu
        };
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(RestoreFromTray);
        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == MouseButtons.Left)
                Dispatcher.Invoke(RestoreFromTray);
        };
    }

    private static System.Drawing.Icon CreateNextPadTrayIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/Assets/NextPad.ico", UriKind.Absolute);
            var streamInfo = System.Windows.Application.GetResourceStream(uri);
            if (streamInfo != null)
            {
                using var stream = streamInfo.Stream;
                return new System.Drawing.Icon(stream, new System.Drawing.Size(32, 32));
            }
        }
        catch
        {
            // Fall back to programmatically drawn icon if resource cannot be loaded.
        }

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var bgBrush = new SolidBrush(Color.FromArgb(255, 37, 99, 235));
            g.FillEllipse(bgBrush, 1, 1, 30, 30);
            using var pen = new Pen(Color.White, 2.5f);
            g.DrawRectangle(pen, 7, 9, 18, 13);
            using var inkPen = new Pen(Color.FromArgb(255, 16, 185, 129), 2.5f);
            g.DrawLine(inkPen, 11, 19, 21, 12);
        }
        return System.Drawing.Icon.FromHandle(bmp.GetHicon());
    }

    public void RestoreFromTray()
    {
        ShowInTaskbar = true;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void MinimizeToTray()
    {
        Hide();
        ShowInTaskbar = false;
        AppendLog("[Background] NEXTPAD minimized to System Tray (host remains active).");
        if (!_trayHintShown && _trayIcon is not null)
        {
            _trayHintShown = true;
            _trayIcon.BalloonTipTitle = "NEXTPAD is running in the background";
            _trayIcon.BalloonTipText = "Your USB/Wi-Fi host stays active. Click the tray icon to reopen, or right-click → Exit NEXTPAD to quit.";
            _trayIcon.ShowBalloonTip(3500);
        }
    }

    public void HandleSystemSessionEnding()
    {
        _allowExplicitExit = true;
        ShutdownAndCleanup();
    }

    private void ExitApplicationExplicitly(bool isSelfUpdateRestart = false)
    {
        _allowExplicitExit = true;
        ShutdownAndCleanup(skipVddDisable: isSelfUpdateRestart);
        System.Windows.Application.Current.Shutdown();
    }

    private void ShutdownAndCleanup(bool skipVddDisable = false)
    {
        if (_cleanupDone) return;
        _cleanupDone = true;

        _uiTimer.Stop();
        _usbTimer.Stop();
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
        try { _overlayWindow?.Close(); } catch { }
        _transportServer.Dispose();
        _inputService.Dispose();
        _updateService.Dispose();

        // Automatically close (disable) the MTT Virtual Display Driver when NEXTPAD exits
        if (_settings.AutoManageVddLifecycle && !skipVddDisable)
        {
            _iddCxInstaller.SetVddEnabledSync(enable: false);
        }

        _iddCxInstaller.Dispose();
        SaveSettings();
    }

    private void ExitAppBtn_Click(object sender, RoutedEventArgs e) => ExitApplicationExplicitly();

    private void InitializeControlsFromSettings()
    {
        LanguageCombo.ItemsSource = LocalizationCatalog.SupportedLanguages;
        LanguageCombo.DisplayMemberPath = nameof(LanguageOption.NativeName);
        LanguageCombo.SelectedItem = LocalizationCatalog.SupportedLanguages
            .FirstOrDefault(l => l.Code.Equals(_settings.LanguageCode, StringComparison.OrdinalIgnoreCase))
            ?? LocalizationCatalog.SupportedLanguages[0];

        SelectComboByTag(ThemeCombo, _settings.Theme.ToString());
        SelectComboByTag(UiStyleCombo, _settings.UiStyle.ToString());
        SelectComboByTag(CornerStyleCombo, _settings.CornerStyle.ToString());
        SelectComboByTag(DensityCombo, _settings.Density.ToString());
        SelectComboByTag(TransportModeCombo, _settings.TransportMode.ToString());
        SelectComboByTag(DisplayModeCombo, _settings.DisplayMode);
        SelectComboByTag(FpsCombo, _settings.TargetFps.ToString());
        SelectComboByTag(QualityCombo, _settings.QualityPreset.ToString());

        ShowCursorCheck.IsChecked = _settings.ShowMouseCursor;
        PalmRejectionCheck.IsChecked = _settings.EnablePalmRejection;
        GesturesCheck.IsChecked = _settings.EnableGestures;
        ClipboardSyncCheck.IsChecked = _settings.EnableClipboardSync;
        AutoCheckUpdatesCheck.IsChecked = _settings.AutoCheckUpdates;
        AutoInstallIddCxCheck.IsChecked = _settings.AutoInstallIddCxOnStartup;
        AutoManageVddCheck.IsChecked = _settings.AutoManageVddLifecycle;
        RunInBackgroundCheck.IsChecked = _settings.RunInBackgroundOnClose;
        StartWithWindowsCheck.IsChecked = _settings.StartWithWindows;
        UpdateStatusText.Text = $"Installed: v{ProtocolConstants.AppVersion}";
        PressureGammaSlider.Value = _settings.PressureCurve.Gamma;
        SmoothingSlider.Value = _settings.InputSmoothing;
        PointerSensitivitySlider.Value = _settings.PointerSensitivity;
        UpdateInputSliderLabels();
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox combo, string tag)
    {
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem cbi && string.Equals(cbi.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = cbi;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private void ApplyLocalization()
    {
        var lang = _settings.LanguageCode;
        var isRtl = LocalizationCatalog.IsRtl(lang);
        RootGrid.FlowDirection = isRtl ? System.Windows.FlowDirection.RightToLeft : System.Windows.FlowDirection.LeftToRight;

        string T(string key) => LocalizationCatalog.Get(lang, key);

        BrandTitleText.Text = T("AppTitle");
        BrandSubtitleText.Text = T("AppSubtitle");
        OfflineBadgeText.Text = T("OfflineReady");
        NavHomeBtn.Content = $"🏠  {T("NavHome")}";
        NavDevicesBtn.Content = $"📱  {T("NavDevices")}";
        NavDisplayBtn.Content = $"🖥️  {T("NavDisplay")}";
        NavInputBtn.Content = $"✒️  {T("NavInput")}";
        NavDrawingBtn.Content = $"🎨  {T("NavDrawing")}";
        NavDeckBtn.Content = $"🎛️  {T("NavControlDeck")}";
        NavPerfBtn.Content = $"📊  {T("NavPerformance")}";
        NavSettingsBtn.Content = $"⚙️  {T("NavSettings")}";
        NavHelpBtn.Content = $"❓  {T("NavHelp")}";
        NavAboutBtn.Content = $"👥  {T("NavAbout")}";

        HomeHeaderText.Text = T("NavHome");
        DevicesHeaderText.Text = T("NavDevices");
        DisplayHeaderText.Text = T("NavDisplay");
        InputHeaderText.Text = T("NavInput");
        DrawingHeaderText.Text = T("NavDrawing");
        ControlDeckHeaderText.Text = T("NavControlDeck");
        PerformanceHeaderText.Text = T("NavPerformance");
        SettingsHeaderText.Text = T("NavSettings");
        HelpHeaderText.Text = T("NavHelp");
        AboutHeaderText.Text = T("AboutTitle");
        AboutSubtitleText.Text = T("AboutSubtitle");
        AboutVersionBadge.Text = $"v{ProtocolConstants.AppVersion} • MIT License";
        Dev1RoleText.Text = T("Dev1Role");
        Dev1BioText.Text = T("Dev1Bio");
        Dev2RoleText.Text = T("Dev2Role");
        Dev2BioText.Text = T("Dev2Bio");
        OpenWebsiteBtn.Content = $"🌐 {T("OpenWebsite")}";
        OpenGitHubBtn.Content = T("OpenGitHub");

        PairingPinLabel.Text = T("PairingPin");
        RegeneratePinBtn.Content = T("RegeneratePin");
        CardUsbTitle.Text = T("UsbStatus");
        CardVddTitle.Text = T("VirtualDisplay");
        MonitorSelectLabel.Text = T("MonitorSelect");
        EnableSecondMonitorBtn.Content = T("EnableSecondMonitor");
        RefreshMonitorsBtn.Content = T("RefreshMonitors");
        TargetFpsLabel.Text = T("TargetFps");
        QualityPresetLabel.Text = T("QualityPreset");
        StylusSettingsLabel.Text = T("StylusSettings");
        ShowCursorCheck.Content = T("ShowMouseCursor");
        ToggleOverlayBtn.Content = T("ToggleOverlay");
        ClearOverlayBtn.Content = T("ClearOverlay");
        AddDeckBtn.Content = T("AddShortcut");
        ExportDeckBtn.Content = T("ExportProfile");
        ImportDeckBtn.Content = T("ImportProfile");
        LanguageLabel.Text = T("Language");
        ThemeLabel.Text = T("Theme");
        CustomizeUiTitle.Text = T("CustomizeUi");
        UiStyleLabel.Text = T("UiStyle");
        AccentColorLabel.Text = T("AccentColor");
        CornerStyleLabel.Text = T("CornerStyle");
        DensityLabel.Text = T("LayoutDensity");
        TransportModeLabel.Text = T("TransportMode");
        ClipboardSyncCheck.Content = T("ClipboardSync");
        AutoCheckUpdatesCheck.Content = T("AutoCheckUpdates");
        AutoInstallIddCxCheck.Content = T("AutoInstallIddCx");
        AutoManageVddCheck.Content = T("AutoManageVdd");
        RunInBackgroundCheck.Content = T("RunInBackground");
        StartWithWindowsCheck.Content = T("StartWithWindows");
        ExitAppBtn.Content = T("ExitApp");
        InstallIddCxBtn.Content = T("InstallIddCx");
        UninstallIddCxBtn.Content = T("UninstallIddCx");
        UpdatesTitleLabel.Text = T("UpdatesTitle");
        CheckUpdatesBtn.Content = T("CheckUpdates");
        SettingsAcceptUpdateBtn.Content = T("AcceptUpdate");
        HomeAcceptUpdateBtn.Content = T("AcceptUpdate");
        UpdateHistoryLabel.Text = T("UpdateHistory");
        RunOnboardingBtn.Content = T("RunOnboarding");
        TrustedDevicesLabel.Text = T("TrustedDevices");
        RemoveDeviceBtn.Content = T("RemoveDevice");
        NoDevicesHint.Text = T("NoDevices");
        DiagnosticsLogsLabel.Text = T("DiagnosticsLogs");
        ClearLogsBtn.Content = T("ClearLogs");
        HostToggleButton.Content = _transportServer.IsRunning ? T("StopHost") : T("StartHost");

        OnbTitleText.Text = T("OnboardingTitle");
        OnbBodyText.Text = T("OnboardingBody");
        OnbStep1Text.Text = T("OnboardingStep1");
        OnbStep2Text.Text = T("OnboardingStep2");
        OnbStep3Text.Text = T("OnboardingStep3");
        OnbStartBtn.Content = T("GetStarted");
        OnbSkipBtn.Content = T("Skip");
    }

    private void SaveSettings() => _settingsStore.Save(_settings);

    private void AppendLog(string line)
    {
        var formatted = $"[{DateTime.Now:HH:mm:ss}] {line}";
        Dispatcher.BeginInvoke(() =>
        {
            LogTextBox.AppendText(formatted + Environment.NewLine);
            if (LogTextBox.Text.Length > 32000)
                LogTextBox.Text = LogTextBox.Text[^20000..];
            LogTextBox.ScrollToEnd();
        });
    }

    private void UpdateHostEndpoints()
    {
        var lanIps = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                        n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
            .Select(a => a.Address.ToString())
            .Distinct()
            .Take(2)
            .ToList();

        var wifiPart = _settings.TransportMode == TransportModePreference.UsbOnly
            ? "Wi-Fi Disabled (USB-Only)"
            : (lanIps.Count > 0 ? string.Join(", ", lanIps.Select(ip => $"{ip}:{_settings.TcpPort}")) : "No LAN IP");

        HostEndpointsText.Text = $"USB Tunnel: 127.0.0.1:{_settings.TcpPort}  |  Local Wi-Fi: {wifiPart}";
    }

    private void RefreshMonitors()
    {
        var monitors = _displayService.EnumerateMonitors();
        MonitorCombo.ItemsSource = monitors;
        MonitorCombo.DisplayMemberPath = nameof(MonitorInfoDto.Name);
        if (monitors.Count > 0)
        {
            var idx = Math.Clamp(_settings.SelectedMonitorIndex, 0, monitors.Count - 1);
            MonitorCombo.SelectedIndex = idx;
        }
    }

    private void RefreshDriverStatus()
    {
        var status = _displayService.CheckVirtualDisplayDriver();
        var vddDev = IddCxInstallerService.QueryMttVddDevice();

        if (vddDev is not null)
        {
            VddSummaryText.Text = vddDev.IsEnabled ? "MTT VDD Active" : "MTT VDD Closed (Disabled)";
            VddDetailStatusText.Text = $"{vddDev.Description} ({vddDev.Manufacturer}) — Status: {vddDev.Status} [{vddDev.InstanceId}]";
            VddRecommendationText.Text = vddDev.IsEnabled
                ? "Virtual Display Driver by MTT is running and will close automatically when NEXTPAD exits."
                : "Virtual Display Driver by MTT is installed but currently disabled. Click 'Enable MTT VDD' to open it.";
            ToggleVddPowerBtn.Visibility = Visibility.Visible;
            ToggleVddPowerBtn.Content = vddDev.IsEnabled
                ? LocalizationCatalog.Get(_settings.LanguageCode, "DisableVdd")
                : LocalizationCatalog.Get(_settings.LanguageCode, "EnableVdd");
        }
        else
        {
            VddSummaryText.Text = status.DriverInstalled ? "IddCx Driver Ready" : "Not Installed (Mirror Only)";
            VddDetailStatusText.Text = status.DriverSummary;
            VddRecommendationText.Text = status.Recommendation;
            ToggleVddPowerBtn.Visibility = Visibility.Collapsed;
        }

        InstallIddCxBtn.Visibility = status.DriverInstalled ? Visibility.Collapsed : Visibility.Visible;
        UninstallIddCxBtn.Visibility = status.DriverInstalled ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task EnsureIddCxDriverOnStartupAsync()
    {
        var vddDev = await Task.Run(IddCxInstallerService.QueryMttVddDevice);
        if (vddDev is not null)
        {
            if (_settings.AutoManageVddLifecycle)
            {
                var shouldBeEnabled = _settings.DisplayMode.Equals("extended", StringComparison.OrdinalIgnoreCase);
                if (shouldBeEnabled && !vddDev.IsEnabled)
                {
                    AppendLog("[VDD] Startup in 2nd Screen mode — starting Virtual Display Driver by MTT...");
                    VddSummaryText.Text = "Opening MTT VDD...";
                    var res = await _iddCxInstaller.SetVddEnabledAsync(enable: true);
                    AppendLog($"[VDD] {res.Message}");
                    if (res.Succeeded) await Task.Delay(800);
                    RefreshDriverStatus();
                    RefreshMonitors();
                    return;
                }
                if (!shouldBeEnabled && vddDev.IsEnabled)
                {
                    AppendLog("[VDD] Startup in Mirror mode — closing Virtual Display Driver by MTT...");
                    VddSummaryText.Text = "Closing MTT VDD...";
                    var res = await _iddCxInstaller.SetVddEnabledAsync(enable: false);
                    AppendLog($"[VDD] {res.Message}");
                    if (res.Succeeded) await Task.Delay(500);
                    RefreshDriverStatus();
                    RefreshMonitors();
                    return;
                }
            }

            AppendLog($"[VDD] Virtual Display Driver by MTT detected ({vddDev.Status}).");
            return;
        }

        if (!_settings.AutoInstallIddCxOnStartup) return;

        var status = _displayService.CheckVirtualDisplayDriver();
        if (status.DriverInstalled)
        {
            AppendLog("[IddCx] Virtual Display Driver already installed.");
            return;
        }

        AppendLog("[IddCx] Driver not installed — starting automatic IddCx setup...");
        await RunIddCxInstallAsync();
    }

    private async void ToggleVddPowerBtn_Click(object sender, RoutedEventArgs e)
    {
        ToggleVddPowerBtn.IsEnabled = false;
        try
        {
            var dev = await Task.Run(IddCxInstallerService.QueryMttVddDevice);
            if (dev is null) return;
            var targetEnable = !dev.IsEnabled;
            VddSummaryText.Text = targetEnable ? "Opening MTT VDD..." : "Closing MTT VDD...";
            var result = await _iddCxInstaller.SetVddEnabledAsync(targetEnable);
            AppendLog($"[VDD] {result.Message}");
            if (result.Succeeded)
            {
                await Task.Delay(700);
            }
            RefreshDriverStatus();
            RefreshMonitors();
        }
        finally
        {
            ToggleVddPowerBtn.IsEnabled = true;
        }
    }

    private async Task RunIddCxInstallAsync()
    {
        if (_isInstallingIddCx) return;
        _isInstallingIddCx = true;
        InstallIddCxBtn.IsEnabled = false;
        VddSummaryText.Text = "Installing IddCx...";

        try
        {
            var progress = new Progress<string>(msg =>
            {
                VddDetailStatusText.Text = msg;
                VddSummaryText.Text = "Installing IddCx...";
            });

            var result = await _iddCxInstaller.InstallWithUacAsync(progress);
            AppendLog($"[IddCx] {result.Message}");
            RefreshDriverStatus();
            RefreshMonitors();

            if (!result.Succeeded)
            {
                VddRecommendationText.Text = result.Message;
            }
            else if (result.RebootRecommended)
            {
                VddRecommendationText.Text = result.Message;
            }
        }
        finally
        {
            _isInstallingIddCx = false;
            InstallIddCxBtn.IsEnabled = true;
        }
    }

    private async void InstallIddCxBtn_Click(object sender, RoutedEventArgs e)
    {
        await RunIddCxInstallAsync();
    }

    private async void UninstallIddCxBtn_Click(object sender, RoutedEventArgs e)
    {
        var confirm = System.Windows.MessageBox.Show(
            "Uninstall the Windows Virtual Display Driver (IddCx)?",
            "Uninstall IddCx Driver",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        UninstallIddCxBtn.IsEnabled = false;
        try
        {
            var result = await _iddCxInstaller.UninstallWithUacAsync();
            AppendLog($"[IddCx] {result.Message}");
            RefreshDriverStatus();
            RefreshMonitors();
        }
        finally
        {
            UninstallIddCxBtn.IsEnabled = true;
        }
    }

    private void RefreshTrustedDevicesList()
    {
        TrustedDevicesList.Items.Clear();
        foreach (var d in _settings.TrustedDevices)
        {
            var caps = d.SupportsStylus ? "Stylus" : "Touch";
            TrustedDevicesList.Items.Add($"{d.DisplayName}  ({d.DeviceId})  |  {caps}  |  {d.MaxRefreshRate}Hz  |  Last: {d.LastSeenUtc.ToLocalTime():g}");
        }
        NoDevicesHint.Visibility = _settings.TrustedDevices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshControlDeckList()
    {
        ControlDeckList.Items.Clear();
        var profile = _settings.ControlDecks.FirstOrDefault();
        if (profile is null)
        {
            profile = ControlDeckProfile.CreateDefault();
            _settings.ControlDecks.Add(profile);
        }
        foreach (var btn in profile.Buttons)
        {
            ControlDeckList.Items.Add($"{btn.Icon}  {btn.Label}   [{btn.Shortcut}]");
        }
    }

    private async Task ScanUsbDevicesAsync()
    {
        if (!_adbService.IsAdbAvailable)
        {
            UsbSummaryText.Text = "ADB not found (install platform-tools for USB auto-tunnel)";
            return;
        }

        var devices = await _adbService.ScanAndConfigureUsbTunnelsAsync(_settings.TcpPort);
        Dispatcher.Invoke(() =>
        {
            UsbDevicesList.Items.Clear();
            if (devices.Count == 0)
            {
                UsbSummaryText.Text = "ADB Ready — Connect USB cable";
                UsbDevicesList.Items.Add("No Android USB devices detected.");
            }
            else
            {
                var readyCount = devices.Count(d => d.TunnelActive);
                UsbSummaryText.Text = readyCount > 0
                    ? $"{readyCount} USB device tunnel active"
                    : $"{devices.Count} device(s) detected (check USB Debugging)";
                foreach (var d in devices)
                {
                    var badge = d.TunnelActive ? "Tunnel Active" : d.State;
                    UsbDevicesList.Items.Add($"{d.Model} ({d.Serial}) — {badge}");
                }
            }
        });
    }

    private void OnClientConnectionChanged(ActiveClientInfo? info)
    {
        Dispatcher.Invoke(() =>
        {
            var lang = _settings.LanguageCode;
            if (info is null)
            {
                ConnectionStatusBadge.Text = LocalizationCatalog.Get(lang, "StatusWaiting");
                StatusDot.Fill = (System.Windows.Media.Brush)FindResource("WarningBrush");
                ActiveClientSummaryText.Text = "None connected";
                if (_trayStatusItem is not null) _trayStatusItem.Text = "Status: Waiting for Device";
                if (_trayIcon is not null) _trayIcon.Text = "NEXTPAD — Waiting for Device";
            }
            else
            {
                ConnectionStatusBadge.Text = $"{LocalizationCatalog.Get(lang, "StatusConnected")}: {info.DeviceName}";
                StatusDot.Fill = (System.Windows.Media.Brush)FindResource("SuccessBrush");
                var stylusInfo = info.Capabilities.SupportsStylus ? "Stylus Ready" : "Touch Only";
                ActiveClientSummaryText.Text = $"{info.DeviceName} via {info.Transport} ({stylusInfo})";
                if (_trayStatusItem is not null) _trayStatusItem.Text = $"Connected: {info.DeviceName}";
                if (_trayIcon is not null) _trayIcon.Text = $"NEXTPAD — Connected ({info.DeviceName})".Length > 63
                    ? $"NEXTPAD — Connected"
                    : $"NEXTPAD — Connected ({info.DeviceName})";
                PairingPinValue.Text = _transportServer.CurrentPin;
                RefreshTrustedDevicesList();
            }
        });
    }

    private void OnControlCommandReceived(ControlCommandMessage cmd)
    {
        Dispatcher.Invoke(() =>
        {
            switch (cmd.Command.ToLowerInvariant())
            {
                case "annotation_begin":
                    EnsureOverlayVisible();
                    _overlayWindow?.BeginStrokeGroup();
                    break;
                case "annotation_end":
                    _overlayWindow?.EndStrokeGroup();
                    break;
                case "annotation_line":
                    if (cmd.Payload is not null)
                    {
                        EnsureOverlayVisible();
                        var x1 = AnnotationOverlayWindow.ParseInvariant(cmd.Payload.GetValueOrDefault("x1"));
                        var y1 = AnnotationOverlayWindow.ParseInvariant(cmd.Payload.GetValueOrDefault("y1"));
                        var x2 = AnnotationOverlayWindow.ParseInvariant(cmd.Payload.GetValueOrDefault("x2"));
                        var y2 = AnnotationOverlayWindow.ParseInvariant(cmd.Payload.GetValueOrDefault("y2"));
                        var color = cmd.Payload.GetValueOrDefault("color", "#EF4444");
                        var size = AnnotationOverlayWindow.ParseInvariant(cmd.Payload.GetValueOrDefault("size"), 4.0);
                        var opacity = AnnotationOverlayWindow.ParseInvariant(cmd.Payload.GetValueOrDefault("opacity"), 1.0);
                        _overlayWindow?.AddLineSegment(x1, y1, x2, y2, color, size <= 0 ? 4 : size, opacity);
                    }
                    break;
                case "annotation_shape":
                    if (cmd.Payload is not null)
                    {
                        EnsureOverlayVisible();
                        var shape = cmd.Payload.GetValueOrDefault("shape", "line");
                        var x1 = AnnotationOverlayWindow.ParseInvariant(cmd.Payload.GetValueOrDefault("x1"));
                        var y1 = AnnotationOverlayWindow.ParseInvariant(cmd.Payload.GetValueOrDefault("y1"));
                        var x2 = AnnotationOverlayWindow.ParseInvariant(cmd.Payload.GetValueOrDefault("x2"));
                        var y2 = AnnotationOverlayWindow.ParseInvariant(cmd.Payload.GetValueOrDefault("y2"));
                        var color = cmd.Payload.GetValueOrDefault("color", "#EF4444");
                        var size = AnnotationOverlayWindow.ParseInvariant(cmd.Payload.GetValueOrDefault("size"), 4.0);
                        var opacity = AnnotationOverlayWindow.ParseInvariant(cmd.Payload.GetValueOrDefault("opacity"), 1.0);
                        _overlayWindow?.AddShape(shape, x1, y1, x2, y2, color, size <= 0 ? 4 : size, opacity);
                    }
                    break;
                case "annotation_undo":
                    _overlayWindow?.UndoLastAnnotation();
                    break;
                case "annotation_erase_index":
                    if (cmd.Payload is not null && int.TryParse(cmd.Payload.GetValueOrDefault("index"), out var eraseIdx))
                        _overlayWindow?.RemoveStrokeAt(eraseIdx);
                    break;
                case "annotation_redo":
                    _overlayWindow?.RedoLastAnnotation();
                    break;
                case "laser":
                    if (cmd.Payload is not null)
                    {
                        EnsureOverlayVisible();
                        var lx = AnnotationOverlayWindow.ParseInvariant(cmd.Payload.GetValueOrDefault("x"));
                        var ly = AnnotationOverlayWindow.ParseInvariant(cmd.Payload.GetValueOrDefault("y"));
                        _overlayWindow?.ShowLaser(lx, ly);
                    }
                    break;
                case "annotation_clear":
                    _overlayWindow?.ClearAnnotations();
                    break;
                case "enable_second_monitor":
                    _ = EnableSecondMonitorAsync();
                    break;
                case "enable_mirror_mode":
                    _settings.DisplayMode = "mirror";
                    _settings.SelectedMonitorIndex = 0;
                    SaveSettings();
                    RefreshMonitors();
                    SyncOverlayToActiveMonitor();
                    _ = _transportServer.NotifyMonitorsUpdatedAsync();
                    break;
                case "clipboard_set":
                    if (_settings.EnableClipboardSync &&
                        cmd.Payload is not null &&
                        cmd.Payload.TryGetValue("text", out var clipText))
                    {
                        try { System.Windows.Clipboard.SetText(clipText); } catch { }
                    }
                    break;
            }
        });
    }

    private void EnsureOverlayVisible()
    {
        if (_overlayWindow is null || !_overlayWindow.IsLoaded)
        {
            _overlayWindow = new AnnotationOverlayWindow();
            _overlayWindow.Show();
        }
        else if (!_overlayWindow.IsVisible)
        {
            _overlayWindow.Show();
        }
        SyncOverlayToActiveMonitor();
    }

    private void SyncOverlayToActiveMonitor()
    {
        if (_overlayWindow is null || !_overlayWindow.IsLoaded) return;
        var mon = _displayService.GetMonitor(_settings.SelectedMonitorIndex);
        if (mon is not null)
        {
            _overlayWindow.SetTargetMonitorBounds(mon.Left, mon.Top, mon.Width, mon.Height);
        }
    }

    private void OnRemoteDisplayModeChanged(string mode, int monitorIndex)
    {
        Dispatcher.Invoke(() =>
        {
            _isInitializing = true;
            SelectComboByTag(DisplayModeCombo, mode);
            RefreshDriverStatus();
            RefreshMonitors();
            if (monitorIndex >= 0 && monitorIndex < MonitorCombo.Items.Count)
                MonitorCombo.SelectedIndex = monitorIndex;
            _isInitializing = false;
            SyncOverlayToActiveMonitor();
        });
    }

    private async Task EnableSecondMonitorAsync()
    {
        var vddDev = await Task.Run(IddCxInstallerService.QueryMttVddDevice);
        if (vddDev is not null && !vddDev.IsEnabled && _settings.AutoManageVddLifecycle)
        {
            AppendLog("[SecondMonitor] Starting Virtual Display Driver by MTT...");
            VddSummaryText.Text = "Opening MTT VDD...";
            var res = await _iddCxInstaller.SetVddEnabledAsync(enable: true);
            AppendLog($"[VDD] {res.Message}");
            if (res.Succeeded)
            {
                await Task.Delay(900);
            }
        }
        else if (vddDev is null)
        {
            var vddStatus = _displayService.CheckVirtualDisplayDriver();
            var monitors = _displayService.EnumerateMonitors();
            if (!vddStatus.DriverInstalled && monitors.Count <= 1)
            {
                AppendLog("[SecondMonitor] No secondary/virtual monitor detected — installing IddCx Virtual Display Driver...");
                await RunIddCxInstallAsync();
                await Task.Delay(800);
            }
        }

        _displayService.ApplyExtendedDesktopTopology();
        await Task.Delay(450);

        var secIdx = _displayService.FindBestSecondaryMonitorIndex();
        Dispatcher.Invoke(() =>
        {
            _isInitializing = true;
            _settings.DisplayMode = "extended";
            _settings.SelectedMonitorIndex = secIdx >= 0 ? secIdx : 0;
            SelectComboByTag(DisplayModeCombo, "extended");
            RefreshDriverStatus();
            RefreshMonitors();
            if (_settings.SelectedMonitorIndex < MonitorCombo.Items.Count)
                MonitorCombo.SelectedIndex = _settings.SelectedMonitorIndex;
            _isInitializing = false;
            SaveSettings();
            SyncOverlayToActiveMonitor();
        });

        await _transportServer.NotifyMonitorsUpdatedAsync();
        AppendLog(secIdx >= 0
            ? $"[SecondMonitor] Extended Desktop active — streaming Monitor #{secIdx + 1} (all touch, stylus, ink & annotate tools mapped to 2nd monitor)."
            : "[SecondMonitor] Extended topology applied. If only 1 monitor appears, approve the IddCx install prompt or enable Display 2 in Windows Display Settings.");
    }

    private async Task EnableMirrorModeAsync()
    {
        Dispatcher.Invoke(() =>
        {
            _isInitializing = true;
            _settings.DisplayMode = "mirror";
            _settings.SelectedMonitorIndex = 0;
            SelectComboByTag(DisplayModeCombo, "mirror");
            if (MonitorCombo.Items.Count > 0)
                MonitorCombo.SelectedIndex = 0;
            _isInitializing = false;
            SaveSettings();
            SyncOverlayToActiveMonitor();
        });

        if (_settings.AutoManageVddLifecycle)
        {
            var vddDev = await Task.Run(IddCxInstallerService.QueryMttVddDevice);
            if (vddDev is not null && vddDev.IsEnabled)
            {
                AppendLog("[Mirror] Switching to Mirror mode — closing Virtual Display Driver by MTT...");
                VddSummaryText.Text = "Closing MTT VDD...";
                var res = await _iddCxInstaller.SetVddEnabledAsync(enable: false);
                AppendLog($"[VDD] {res.Message}");
                if (res.Succeeded)
                {
                    await Task.Delay(500);
                }
            }
        }

        Dispatcher.Invoke(() =>
        {
            _isInitializing = true;
            RefreshDriverStatus();
            RefreshMonitors();
            if (MonitorCombo.Items.Count > 0)
                MonitorCombo.SelectedIndex = 0;
            _isInitializing = false;
            SyncOverlayToActiveMonitor();
        });

        await _transportServer.NotifyMonitorsUpdatedAsync();
        AppendLog("[Mirror] Screen Mirroring active (Primary monitor) — virtual display closed.");
    }

    private async void EnableSecondMonitorBtn_Click(object sender, RoutedEventArgs e)
    {
        EnableSecondMonitorBtn.IsEnabled = false;
        try
        {
            await EnableSecondMonitorAsync();
        }
        finally
        {
            EnableSecondMonitorBtn.IsEnabled = true;
        }
    }

    private void UpdateTelemetryUi()
    {
        var snap = _telemetry.GetSnapshot();
        HomeFpsText.Text = $"{snap.MeasuredFps:0.0} FPS";
        HomeCapEncText.Text = $"{snap.CaptureMs + snap.EncodeMs:0.1} ms";
        HomeRttText.Text = $"{snap.TransportRttMs:0.1} ms";
        HomeInkText.Text = _inputService.IsWindowsInkPenActive ? "Windows Ink Active" : "Ready (Auto)";

        PerfFpsText.Text = $"{snap.MeasuredFps:0.0} / {snap.TargetFps} Hz";
        PerfCapEncText.Text = $"{snap.CaptureMs:0.1} ms / {snap.EncodeMs:0.1} ms";
        PerfRttBitrateText.Text = $"{snap.TransportRttMs:0.1} ms | {snap.BitrateKbps:0} kbps";
        PerfDroppedText.Text = snap.DroppedFrames.ToString();

        if (_lastClientTelemetry?.BatteryPercent is int bat)
            PerfBatteryText.Text = $"{bat}% ({_lastClientTelemetry.TemperatureC?.ToString("0.0") ?? "--"} °C)";

        PerfHonestyText.Text = _transportServer.ActiveClient is null
            ? "Idle"
            : snap.SustainingTargetFps
                ? $"Sustaining {snap.TargetFps} Hz target"
                : $"Below {snap.TargetFps} Hz target (measured {snap.MeasuredFps:0.0} FPS)";
    }

    private void NavButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string target) return;

        PanelHome.Visibility = target == "Home" ? Visibility.Visible : Visibility.Collapsed;
        PanelDevices.Visibility = target == "Devices" ? Visibility.Visible : Visibility.Collapsed;
        PanelDisplay.Visibility = target == "Display" ? Visibility.Visible : Visibility.Collapsed;
        PanelInput.Visibility = target == "Input" ? Visibility.Visible : Visibility.Collapsed;
        PanelDrawing.Visibility = target == "Drawing" ? Visibility.Visible : Visibility.Collapsed;
        PanelControlDeck.Visibility = target == "ControlDeck" ? Visibility.Visible : Visibility.Collapsed;
        PanelPerformance.Visibility = target == "Performance" ? Visibility.Visible : Visibility.Collapsed;
        PanelSettings.Visibility = target == "Settings" ? Visibility.Visible : Visibility.Collapsed;
        PanelHelp.Visibility = target == "Help" ? Visibility.Visible : Visibility.Collapsed;
        PanelAbout.Visibility = target == "About" ? Visibility.Visible : Visibility.Collapsed;
        SetActiveNavButton(target);
    }

    private void SetActiveNavButton(string activeTag)
    {
        var normalStyle = (Style)Resources["NavButtonStyle"];
        var activeStyle = (Style)Resources["NavActiveButtonStyle"];
        foreach (var b in new[] { NavHomeBtn, NavDevicesBtn, NavDisplayBtn, NavInputBtn, NavDrawingBtn, NavDeckBtn, NavPerfBtn, NavSettingsBtn, NavHelpBtn, NavAboutBtn })
        {
            b.Style = string.Equals(b.Tag?.ToString(), activeTag, StringComparison.OrdinalIgnoreCase)
                ? activeStyle
                : normalStyle;
        }
    }

    private void OpenWebsiteBtn_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://abdalrahmanothman01.github.io/NextPad/") { UseShellExecute = true }); } catch { }
    }

    private void OpenGitHubBtn_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://github.com/AbdalrahmanOthman01/NextPad") { UseShellExecute = true }); } catch { }
    }

    private void OpenAbdalrahmanGitHub_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://github.com/AbdalrahmanOthman01") { UseShellExecute = true }); } catch { }
    }

    private void HostToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_transportServer.IsRunning)
            _transportServer.Stop();
        else
            _transportServer.Start();

        HostToggleButton.Content = _transportServer.IsRunning
            ? LocalizationCatalog.Get(_settings.LanguageCode, "StopHost")
            : LocalizationCatalog.Get(_settings.LanguageCode, "StartHost");
        if (_trayToggleHostItem is not null)
            _trayToggleHostItem.Text = _transportServer.IsRunning ? "Stop Host" : "Start Host";
    }

    private void RegeneratePinBtn_Click(object sender, RoutedEventArgs e)
    {
        PairingPinValue.Text = _transportServer.RegeneratePin();
    }

    private async void ScanUsbBtn_Click(object sender, RoutedEventArgs e) => await ScanUsbDevicesAsync();

    private void RemoveDeviceBtn_Click(object sender, RoutedEventArgs e)
    {
        var idx = TrustedDevicesList.SelectedIndex;
        if (idx >= 0 && idx < _settings.TrustedDevices.Count)
        {
            _settings.TrustedDevices.RemoveAt(idx);
            SaveSettings();
            RefreshTrustedDevicesList();
        }
    }

    private void RefreshMonitorsBtn_Click(object sender, RoutedEventArgs e) => RefreshMonitors();

    private void MonitorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || MonitorCombo.SelectedIndex < 0) return;
        _settings.SelectedMonitorIndex = MonitorCombo.SelectedIndex;
        SaveSettings();
        SyncOverlayToActiveMonitor();
        _ = _transportServer.NotifyMonitorsUpdatedAsync();
    }

    private void DisplaySettingsChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (DisplayModeCombo.SelectedItem is ComboBoxItem modeItem && modeItem.Tag is string mode)
        {
            var prevMode = _settings.DisplayMode;
            _settings.DisplayMode = mode;
            if (!string.Equals(prevMode, mode, StringComparison.OrdinalIgnoreCase))
            {
                if (mode.Equals("extended", StringComparison.OrdinalIgnoreCase))
                    _ = EnableSecondMonitorAsync();
                else if (mode.Equals("mirror", StringComparison.OrdinalIgnoreCase))
                    _ = EnableMirrorModeAsync();
            }
        }

        if (FpsCombo.SelectedItem is ComboBoxItem fpsItem && int.TryParse(fpsItem.Tag?.ToString(), out var fps))
        {
            _settings.TargetFps = fps;
            _telemetry.SetTargetFps(fps);
        }

        if (QualityCombo.SelectedItem is ComboBoxItem qItem && Enum.TryParse<QualityPreset>(qItem.Tag?.ToString(), out var preset))
        {
            _settings.QualityPreset = preset;
            (_settings.MaxStreamWidth, _settings.JpegQuality) = preset switch
            {
                QualityPreset.LowLatency => (1280, 62),
                QualityPreset.HighQuality => (2560, 86),
                _ => (1920, 74)
            };
        }
        SaveSettings();
    }

    private void RecheckDriverBtn_Click(object sender, RoutedEventArgs e) => RefreshDriverStatus();

    private void OpenDisplaySettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:display") { UseShellExecute = true }); } catch { }
    }

    private void InputSettingsChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _settings.ShowMouseCursor = ShowCursorCheck.IsChecked == true;
        _settings.EnablePalmRejection = PalmRejectionCheck.IsChecked == true;
        _settings.EnableGestures = GesturesCheck.IsChecked == true;
        SaveSettings();
    }

    private void InputSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        _settings.PressureCurve = _settings.PressureCurve with { Gamma = (float)PressureGammaSlider.Value };
        _settings.InputSmoothing = (float)SmoothingSlider.Value;
        _settings.PointerSensitivity = (float)PointerSensitivitySlider.Value;
        UpdateInputSliderLabels();
        SaveSettings();
    }

    private void UpdateInputSliderLabels()
    {
        PressureGammaLabel.Text = $"Pressure Curve Gamma: {PressureGammaSlider.Value:0.00}";
        SmoothingLabel.Text = $"Input Smoothing: {SmoothingSlider.Value * 100:0}%";
        PointerSensitivityLabel.Text = $"Pointer Sensitivity: {PointerSensitivitySlider.Value:0.00}x";
    }

    private void ToggleOverlayBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_overlayWindow is not null && _overlayWindow.IsVisible)
        {
            _overlayWindow.Hide();
            AppendLog("[Drawing] Annotation overlay hidden.");
        }
        else
        {
            EnsureOverlayVisible();
            AppendLog("[Drawing] Annotation overlay active.");
        }
    }

    private void ClearOverlayBtn_Click(object sender, RoutedEventArgs e) => _overlayWindow?.ClearAnnotations();
    private void UndoOverlayBtn_Click(object sender, RoutedEventArgs e) => _overlayWindow?.UndoLastAnnotation();
    private void RedoOverlayBtn_Click(object sender, RoutedEventArgs e) => _overlayWindow?.RedoLastAnnotation();

    private void ToggleFullDisplayBtn_Click(object sender, RoutedEventArgs e) => ToggleFullDisplay();

    private void MainWindow_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.F11)
        {
            ToggleFullDisplay();
            e.Handled = true;
        }
        else if (e.Key == System.Windows.Input.Key.Escape && _isFullDisplay)
        {
            ToggleFullDisplay();
            e.Handled = true;
        }
    }

    private void ToggleFullDisplay()
    {
        if (!_isFullDisplay)
        {
            _prevWindowState = WindowState;
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
            _isFullDisplay = true;
            ToggleFullDisplayBtn.Content = "Exit Full Display (Esc)";
        }
        else
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            WindowState = _prevWindowState == WindowState.Minimized ? WindowState.Normal : _prevWindowState;
            _isFullDisplay = false;
            ToggleFullDisplayBtn.Content = "Full Display (F11)";
        }
    }

    private void FreezeScreenBtn_Click(object sender, RoutedEventArgs e)
    {
        _captureService.IsFrozen = !_captureService.IsFrozen;
        FreezeScreenBtn.Content = _captureService.IsFrozen ? "Freeze Stream: ON" : "Freeze Stream: OFF";
    }

    private void AddDeckBtn_Click(object sender, RoutedEventArgs e)
    {
        var label = NewBtnLabelBox.Text.Trim();
        var shortcut = NewBtnShortcutBox.Text.Trim();
        if (string.IsNullOrEmpty(label) || string.IsNullOrEmpty(shortcut)) return;

        var profile = _settings.ControlDecks.First();
        profile.Buttons.Add(new ControlDeckButton { Label = label, Shortcut = shortcut, Icon = "⚡" });
        SaveSettings();
        RefreshControlDeckList();
    }

    private void TestDeckBtn_Click(object sender, RoutedEventArgs e)
    {
        var idx = ControlDeckList.SelectedIndex;
        var profile = _settings.ControlDecks.FirstOrDefault();
        if (profile is not null && idx >= 0 && idx < profile.Buttons.Count)
        {
            _inputService.ExecuteShortcutString(profile.Buttons[idx].Shortcut);
            AppendLog($"[ControlDeck] Executed {profile.Buttons[idx].Shortcut}");
        }
    }

    private void DeleteDeckBtn_Click(object sender, RoutedEventArgs e)
    {
        var idx = ControlDeckList.SelectedIndex;
        var profile = _settings.ControlDecks.FirstOrDefault();
        if (profile is not null && idx >= 0 && idx < profile.Buttons.Count)
        {
            profile.Buttons.RemoveAt(idx);
            SaveSettings();
            RefreshControlDeckList();
        }
    }

    private void ExportDeckBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "JSON Profile (*.json)|*.json", FileName = "nextpad-deck.json" };
        if (dlg.ShowDialog() == true)
        {
            var store = new JsonStore<List<ControlDeckProfile>>(dlg.FileName);
            store.Save(_settings.ControlDecks);
            AppendLog($"[ControlDeck] Exported profiles to {dlg.FileName}");
        }
    }

    private void ImportDeckBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "JSON Profile (*.json)|*.json" };
        if (dlg.ShowDialog() == true)
        {
            var store = new JsonStore<List<ControlDeckProfile>>(dlg.FileName);
            var imported = store.Load();
            if (imported.Count > 0)
            {
                _settings.ControlDecks = imported;
                SaveSettings();
                RefreshControlDeckList();
                AppendLog($"[ControlDeck] Imported {imported.Count} profile(s).");
            }
        }
    }

    private void ClearLogsBtn_Click(object sender, RoutedEventArgs e) => LogTextBox.Clear();

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || LanguageCombo.SelectedItem is not LanguageOption opt) return;
        _settings.LanguageCode = opt.Code;
        SaveSettings();
        ApplyLocalization();
    }

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || ThemeCombo.SelectedItem is not ComboBoxItem item) return;
        if (Enum.TryParse<ThemePreference>(item.Tag?.ToString(), out var pref))
        {
            _settings.Theme = pref;
            SaveSettings();
            App.ApplyAppearance(_settings, this);
        }
    }

    private void UiCustomizationChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (UiStyleCombo.SelectedItem is ComboBoxItem styleItem && Enum.TryParse<UiStylePreference>(styleItem.Tag?.ToString(), out var style))
            _settings.UiStyle = style;
        if (CornerStyleCombo.SelectedItem is ComboBoxItem cornerItem && Enum.TryParse<UiCornerPreference>(cornerItem.Tag?.ToString(), out var corner))
            _settings.CornerStyle = corner;
        if (DensityCombo.SelectedItem is ComboBoxItem densityItem && Enum.TryParse<UiDensityPreference>(densityItem.Tag?.ToString(), out var density))
            _settings.Density = density;

        SaveSettings();
        App.ApplyAppearance(_settings, this);
        UpdateAccentSwatchSelection();
    }

    private void AccentSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string tag) return;
        if (Enum.TryParse<UiAccentPreference>(tag, out var accent))
        {
            _settings.Accent = accent;
            SaveSettings();
            App.ApplyAppearance(_settings, this);
            UpdateAccentSwatchSelection();
        }
    }

    private void UpdateAccentSwatchSelection()
    {
        ActiveStyleBadge.Text = _settings.UiStyle switch
        {
            UiStylePreference.AppleGlass => "Apple Glass",
            UiStylePreference.Elevated => "Studio Elevated",
            _ => "Classic Crisp"
        };

        foreach (var swatch in new[] { SwatchBlue, SwatchIndigo, SwatchEmerald, SwatchRose, SwatchAmber, SwatchViolet })
        {
            var isSelected = string.Equals(swatch.Tag?.ToString(), _settings.Accent.ToString(), StringComparison.OrdinalIgnoreCase);
            swatch.Content = isSelected ? "✓" : "";
            swatch.Foreground = System.Windows.Media.Brushes.White;
            swatch.FontWeight = FontWeights.Bold;
            swatch.BorderBrush = isSelected ? System.Windows.Media.Brushes.White : System.Windows.Media.Brushes.Transparent;
            swatch.BorderThickness = isSelected ? new Thickness(2.5) : new Thickness(0);
        }
    }

    private void TransportModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || TransportModeCombo.SelectedItem is not ComboBoxItem item) return;
        if (Enum.TryParse<TransportModePreference>(item.Tag?.ToString(), out var mode))
        {
            _settings.TransportMode = mode;
            SaveSettings();
            if (_transportServer.IsRunning)
            {
                _transportServer.Stop();
                _transportServer.Start();
            }
            UpdateHostEndpoints();
        }
    }

    private void SettingsToggleChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _settings.EnableClipboardSync = ClipboardSyncCheck.IsChecked == true;
        _settings.AutoCheckUpdates = AutoCheckUpdatesCheck.IsChecked == true;
        _settings.AutoInstallIddCxOnStartup = AutoInstallIddCxCheck.IsChecked == true;
        _settings.AutoManageVddLifecycle = AutoManageVddCheck.IsChecked == true;
        _settings.RunInBackgroundOnClose = RunInBackgroundCheck.IsChecked == true;
        var startWithWin = StartWithWindowsCheck.IsChecked == true;
        if (_settings.StartWithWindows != startWithWin)
        {
            _settings.StartWithWindows = startWithWin;
            App.SetStartWithWindows(startWithWin);
        }
        SaveSettings();
    }

    private void RenderUpdateHistory(List<ReleaseHistoryEntry> history)
    {
        var current = ProtocolConstants.AppVersion;
        var items = history.Select(r =>
        {
            var badge = UpdateLogic.IsNewerVersion(r.Version, current)
                ? "[NEW UPDATE]"
                : UpdateLogic.NormalizeVersion(r.Version) == UpdateLogic.NormalizeVersion(current)
                    ? "[INSTALLED]"
                    : "[PREVIOUS]";
            var header = $"{r.TagName}  {badge}  •  {r.PublishedAtUtc.ToLocalTime():yyyy-MM-dd}  —  {r.Title}";
            return new UpdateHistoryViewItem(header, r.ReleaseNotes);
        }).ToList();

        UpdateHistoryList.ItemsSource = items;
    }

    private async Task CheckForUpdatesAsync(bool silentIfUpToDate)
    {
        CheckUpdatesBtn.IsEnabled = false;
        if (!silentIfUpToDate)
            UpdateStatusText.Text = "Checking GitHub Releases...";

        try
        {
            var result = await _updateService.CheckForUpdatesAsync();
            RenderUpdateHistory(result.History);
            UpdateStatusText.Text = result.StatusMessage;

            if (result.UpdateAvailable && result.LatestRelease is not null)
            {
                _pendingUpdateRelease = result.LatestRelease;
                SettingsAcceptUpdateBtn.Visibility = Visibility.Visible;
                HomeUpdateBanner.Visibility = Visibility.Visible;
                HomeUpdateTitleText.Text = $"Update Available: {result.LatestRelease.TagName}";
                HomeUpdateDetailText.Text = $"{result.LatestRelease.Title} — Click Accept to download and install directly from GitHub.";
            }
            else
            {
                _pendingUpdateRelease = null;
                SettingsAcceptUpdateBtn.Visibility = Visibility.Collapsed;
                HomeUpdateBanner.Visibility = Visibility.Collapsed;
            }
        }
        finally
        {
            CheckUpdatesBtn.IsEnabled = true;
        }
    }

    private async void CheckUpdatesBtn_Click(object sender, RoutedEventArgs e)
    {
        await CheckForUpdatesAsync(silentIfUpToDate: false);
    }

    private async void AcceptUpdateBtn_Click(object sender, RoutedEventArgs e)
    {
        var release = _pendingUpdateRelease;
        if (release is null) return;

        var confirm = System.Windows.MessageBox.Show(
            $"Download and install NEXTPAD {release.TagName} directly from GitHub?\n\n{release.ReleaseNotes}\n\nNEXTPAD will automatically restart after the download completes.",
            $"Install NEXTPAD {release.TagName}",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        HomeAcceptUpdateBtn.IsEnabled = false;
        SettingsAcceptUpdateBtn.IsEnabled = false;
        CheckUpdatesBtn.IsEnabled = false;
        UpdateProgressBar.Visibility = Visibility.Visible;
        UpdateProgressBar.Value = 0;
        UpdateStatusText.Text = $"Downloading {release.TagName} from GitHub...";

        try
        {
            var progress = new Progress<double>(pct =>
            {
                UpdateProgressBar.Value = pct;
                UpdateStatusText.Text = $"Downloading {release.TagName}: {pct:0}%";
            });

            var stagedExe = await _updateService.DownloadAndStageUpdateAsync(release, progress);
            UpdateStatusText.Text = "Applying update and restarting NEXTPAD...";
            _updateService.LaunchSelfUpdaterAndPrepareExit(stagedExe);
            ExitApplicationExplicitly(isSelfUpdateRestart: true);
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = $"Update failed: {ex.Message}";
            AppendLog($"[Updates] Download/install error: {ex.Message}");
            HomeAcceptUpdateBtn.IsEnabled = true;
            SettingsAcceptUpdateBtn.IsEnabled = true;
            CheckUpdatesBtn.IsEnabled = true;
            UpdateProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private void RunOnboardingBtn_Click(object sender, RoutedEventArgs e)
    {
        OnboardingOverlay.Visibility = Visibility.Visible;
    }

    private void CloseOnboarding_Click(object sender, RoutedEventArgs e)
    {
        OnboardingOverlay.Visibility = Visibility.Collapsed;
        _settings.OnboardingCompleted = true;
        SaveSettings();
    }
}
