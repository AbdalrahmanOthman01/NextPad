using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using NextPad.Core.Models;
using NextPad.Core.Protocol;
using NextPad.Core.Security;
using NextPad.Core.Services;

namespace NextPad.Host.Services;

public sealed record ActiveClientInfo(
    string DeviceId,
    string DeviceName,
    string RemoteEndpoint,
    string Transport,
    DeviceCapabilitiesDto Capabilities
);

public sealed class TransportServerService : IDisposable
{
    private readonly AppSettings _settings;
    private readonly Action _saveSettings;
    private readonly VirtualDisplayService _displayService;
    private readonly IddCxInstallerService _iddCxInstaller;
    private readonly ScreenCaptureService _captureService;
    private readonly InputInjectionService _inputService;
    private readonly TelemetryTracker _telemetry;
    private readonly Action<string> _log;

    private CancellationTokenSource? _cts;
    private TcpListener? _listener;
    private UdpClient? _discoveryUdp;
    private Task? _acceptLoop;
    private Task? _discoveryLoop;

    private string _currentPin = PairingAuthenticator.GeneratePairingPin();
    private ActiveClientInfo? _activeClient;
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    public event Action<ActiveClientInfo?>? ClientConnectionChanged;
    public event Action<ControlCommandMessage>? ControlCommandReceived;
    public event Action<TelemetryReportMessage>? ClientTelemetryReceived;
    public event Action<string, int>? DisplayModeChanged;

    private NetworkStream? _activeStream;

    public string CurrentPin => _currentPin;
    public bool IsRunning => _cts is not null && !_cts.IsCancellationRequested;
    public ActiveClientInfo? ActiveClient => _activeClient;

    public TransportServerService(
        AppSettings settings,
        Action saveSettings,
        VirtualDisplayService displayService,
        IddCxInstallerService iddCxInstaller,
        ScreenCaptureService captureService,
        InputInjectionService inputService,
        TelemetryTracker telemetry,
        Action<string> log)
    {
        _settings = settings;
        _saveSettings = saveSettings;
        _displayService = displayService;
        _iddCxInstaller = iddCxInstaller;
        _captureService = captureService;
        _inputService = inputService;
        _telemetry = telemetry;
        _log = log;
    }

    public string RegeneratePin()
    {
        _currentPin = PairingAuthenticator.GeneratePairingPin();
        _log($"[Security] Generated new 6-digit pairing PIN.");
        return _currentPin;
    }

    public void Start()
    {
        if (IsRunning) return;
        _cts = new CancellationTokenSource();

        var bindAddress = _settings.TransportMode == TransportModePreference.UsbOnly
            ? IPAddress.Loopback
            : IPAddress.Any;

        _listener = new TcpListener(bindAddress, _settings.TcpPort);
        _listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        _listener.Start();
        _log($"[Transport] Host listening on {bindAddress}:{_settings.TcpPort} ({_settings.TransportMode})");

        _acceptLoop = Task.Run(() => AcceptLoopAsync(_cts.Token));

        if (_settings.TransportMode != TransportModePreference.UsbOnly)
        {
            StartUdpDiscovery(_cts.Token);
        }
        else
        {
            _log("[Transport] USB-Only mode active: LAN UDP discovery disabled.");
        }
    }

    public void Stop()
    {
        if (!IsRunning) return;
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        try { _discoveryUdp?.Close(); } catch { }
        _listener = null;
        _discoveryUdp = null;
        _activeClient = null;
        ClientConnectionChanged?.Invoke(null);
        _telemetry.Reset();
        _log("[Transport] Host stopped.");
    }

    private void StartUdpDiscovery(CancellationToken ct)
    {
        try
        {
            _discoveryUdp = new UdpClient(ProtocolConstants.DefaultUdpDiscoveryPort)
            {
                EnableBroadcast = true
            };
            _discoveryLoop = Task.Run(async () =>
            {
                while (!ct.IsCancellationRequested)
                {
                    try
                    {
                        var result = await _discoveryUdp.ReceiveAsync(ct).ConfigureAwait(false);
                        var msg = Encoding.UTF8.GetString(result.Buffer);
                        if (msg.StartsWith(ProtocolConstants.DiscoveryMagic, StringComparison.Ordinal))
                        {
                            var replyPayload = JsonSerializer.Serialize(new
                            {
                                hostName = Environment.MachineName,
                                port = _settings.TcpPort,
                                version = ProtocolConstants.AppVersion
                            });
                            var replyBytes = Encoding.UTF8.GetBytes($"NEXTPAD_HOST_V1|{replyPayload}");
                            await _discoveryUdp.SendAsync(replyBytes, result.RemoteEndPoint, ct).ConfigureAwait(false);
                        }
                    }
                    catch (OperationCanceledException) { break; }
                    catch { /* ignore transient UDP packets */ }
                }
            }, ct);
        }
        catch (Exception ex)
        {
            _log($"[Discovery] UDP discovery unavailable (port {ProtocolConstants.DefaultUdpDiscoveryPort}): {ex.Message}");
        }
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener is not null)
        {
            try
            {
                var tcpClient = await _listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                tcpClient.NoDelay = true;
                tcpClient.SendBufferSize = 1024 * 1024;
                tcpClient.ReceiveBufferSize = 256 * 1024;
                _ = Task.Run(() => HandleClientSessionAsync(tcpClient, ct), ct);
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (Exception ex)
            {
                _log($"[Transport] Accept error: {ex.Message}");
                await Task.Delay(300, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleClientSessionAsync(TcpClient client, CancellationToken hostCt)
    {
        using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(hostCt);
        var remote = client.Client.RemoteEndPoint?.ToString() ?? "unknown";
        var isLoopback = remote.StartsWith("127.0.0.1", StringComparison.Ordinal) || remote.StartsWith("[::1]", StringComparison.Ordinal);

        if (_settings.TransportMode == TransportModePreference.UsbOnly && !isLoopback)
        {
            _log($"[Security] Rejected non-loopback connection from {remote} in USB-Only mode.");
            client.Close();
            return;
        }

        _log($"[Transport] Incoming connection from {remote}");
        var authenticated = false;
        var challengeHex = PairingAuthenticator.GenerateChallengeHex();
        HelloMessage? hello = null;
        Task? streamTask = null;

        try
        {
            await using var stream = client.GetStream();
            while (!sessionCts.IsCancellationRequested)
            {
                var frame = await ProtocolFrame.ReadAsync(stream, sessionCts.Token).ConfigureAwait(false);
                if (frame is null) break;

                switch (frame.Type)
                {
                    case MessageType.Hello:
                    {
                        hello = frame.ReadJson<HelloMessage>();
                        if (hello is null) throw new InvalidDataException("Malformed Hello message.");

                        var existing = _settings.TrustedDevices.FirstOrDefault(d => d.DeviceId == hello.DeviceId);
                        var monitors = _displayService.EnumerateMonitors();
                        var vdd = _displayService.CheckVirtualDisplayDriver();

                        var ack = new HelloAckMessage(
                            HostName: Environment.MachineName,
                            HostVersion: ProtocolConstants.AppVersion,
                            RequiresPairing: existing is null,
                            PairingChallengeHex: challengeHex,
                            SessionId: Guid.NewGuid().ToString("N")[..12],
                            Monitors: monitors,
                            VirtualDisplayStatus: vdd.DriverSummary
                        );
                        await SendFrameSafeAsync(stream, ProtocolFrame.FromJson(MessageType.HelloAck, ack), sessionCts.Token).ConfigureAwait(false);
                        break;
                    }

                    case MessageType.PairRequest:
                    {
                        var req = frame.ReadJson<PairRequestMessage>();
                        if (req is null) throw new InvalidDataException("Malformed PairRequest.");

                        var response = AuthorizeDevice(req, challengeHex, hello);
                        await SendFrameSafeAsync(stream, ProtocolFrame.FromJson(MessageType.PairResponse, response), sessionCts.Token).ConfigureAwait(false);

                        if (response.Accepted)
                        {
                            authenticated = true;
                            _activeStream = stream;
                            var transport = isLoopback ? "USB (ADB Tunnel)" : "Local Wi-Fi";
                            var caps = hello?.Capabilities ?? new DeviceCapabilitiesDto(60, false, false, false, false, 1920, 1080, transport);
                            _activeClient = new ActiveClientInfo(req.DeviceId, req.DeviceName, remote, transport, caps);
                            ClientConnectionChanged?.Invoke(_activeClient);
                            _log($"[Security] Authenticated {req.DeviceName} via {transport}.");

                            streamTask ??= Task.Run(() => StreamVideoLoopAsync(stream, sessionCts.Token), sessionCts.Token);
                        }
                        else
                        {
                            _log($"[Security] Rejected pairing from {req.DeviceName}: {response.ErrorReason}");
                        }
                        break;
                    }

                    case MessageType.HeartbeatPing:
                    {
                        var ping = HeartbeatPingPacket.Parse(frame.Payload);
                        var hostUs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000L;
                        var pong = new HeartbeatPongPacket(ping.ClientTimestampUs, hostUs);
                        await SendFrameSafeAsync(stream, new ProtocolFrame(MessageType.HeartbeatPong, FrameFlags.Authenticated, pong.ToBytes()), sessionCts.Token).ConfigureAwait(false);
                        break;
                    }

                    case MessageType.DisplayConfig:
                    {
                        if (!authenticated) break;
                        var cfg = frame.ReadJson<DisplayConfigMessage>();
                        if (cfg is not null)
                        {
                            if (cfg.Mode.Equals("extended", StringComparison.OrdinalIgnoreCase))
                            {
                                if (_settings.AutoManageVddLifecycle)
                                {
                                    var vddBefore = IddCxInstallerService.QueryMttVddDevice();
                                    if (vddBefore is not null && !vddBefore.IsEnabled)
                                    {
                                        _log("[VDD] Starting MTT Virtual Display Adapter for 2nd Screen mode...");
                                        var res = await _iddCxInstaller.SetVddEnabledAsync(enable: true, sessionCts.Token).ConfigureAwait(false);
                                        if (res.Succeeded)
                                        {
                                            await Task.Delay(900, sessionCts.Token).ConfigureAwait(false);
                                        }
                                    }
                                }
                                _displayService.ApplyExtendedDesktopTopology();
                                await Task.Delay(350, sessionCts.Token).ConfigureAwait(false);
                                var secIdx = _displayService.FindBestSecondaryMonitorIndex();
                                _settings.SelectedMonitorIndex = secIdx >= 0 ? secIdx : Math.Max(0, cfg.MonitorIndex);
                            }
                            else
                            {
                                _settings.SelectedMonitorIndex = Math.Max(0, cfg.MonitorIndex);
                                _settings.DisplayMode = cfg.Mode;
                                if (_settings.AutoManageVddLifecycle && cfg.Mode.Equals("mirror", StringComparison.OrdinalIgnoreCase))
                                {
                                    var vddBefore = IddCxInstallerService.QueryMttVddDevice();
                                    if (vddBefore is not null && vddBefore.IsEnabled)
                                    {
                                        _log("[VDD] Closing MTT Virtual Display Adapter for Mirror mode...");
                                        var res = await _iddCxInstaller.SetVddEnabledAsync(enable: false, sessionCts.Token).ConfigureAwait(false);
                                        if (res.Succeeded)
                                        {
                                            await Task.Delay(500, sessionCts.Token).ConfigureAwait(false);
                                            _settings.SelectedMonitorIndex = 0;
                                        }
                                    }
                                }
                            }
                            _settings.TargetFps = Math.Clamp(cfg.TargetFps, 15, 144);
                            _settings.MaxStreamWidth = Math.Clamp(cfg.TargetWidth, 640, 3840);
                            _settings.JpegQuality = Math.Clamp(cfg.Quality, 30, 95);
                            _settings.DisplayMode = cfg.Mode;
                            _telemetry.SetTargetFps(_settings.TargetFps);
                            _saveSettings();
                            DisplayModeChanged?.Invoke(_settings.DisplayMode, _settings.SelectedMonitorIndex);
                            await SendMonitorsSyncAsync(stream, sessionCts.Token).ConfigureAwait(false);
                            _log($"[Display] Updated stream config: {cfg.Mode}, monitor #{_settings.SelectedMonitorIndex}, {cfg.TargetWidth}px @ {cfg.TargetFps} FPS (Q={cfg.Quality})");
                        }
                        break;
                    }

                    case MessageType.PointerEvent:
                    {
                        if (!authenticated)
                        {
                            _log("[Security] Blocked unauthenticated PointerEvent.");
                            break;
                        }
                        var ptr = PointerEventPacket.Parse(frame.Payload);
                        _inputService.InjectPointer(ptr, _settings);
                        break;
                    }

                    case MessageType.StylusEvent:
                    {
                        if (!authenticated)
                        {
                            _log("[Security] Blocked unauthenticated StylusEvent.");
                            break;
                        }
                        var sty = StylusEventPacket.Parse(frame.Payload);
                        _inputService.InjectStylus(sty, _settings);
                        break;
                    }

                    case MessageType.KeyEvent:
                    {
                        if (!authenticated)
                        {
                            _log("[Security] Blocked unauthenticated KeyEvent.");
                            break;
                        }
                        var keyMsg = frame.ReadJson<KeyEventMessage>();
                        if (keyMsg is not null) _inputService.InjectKeyEvent(keyMsg);
                        break;
                    }

                    case MessageType.ControlCommand:
                    {
                        if (!authenticated)
                        {
                            _log("[Security] Blocked unauthenticated ControlCommand.");
                            break;
                        }
                        var cmd = frame.ReadJson<ControlCommandMessage>();
                        if (cmd is not null) HandleControlCommand(cmd);
                        break;
                    }

                    case MessageType.TelemetryReport:
                    {
                        var report = frame.ReadJson<TelemetryReportMessage>();
                        if (report is not null)
                        {
                            if (report.TransportRttMs > 0)
                                _telemetry.RecordTransportRtt(report.TransportRttMs);
                            ClientTelemetryReceived?.Invoke(report);
                        }
                        break;
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _log($"[Transport] Session closed ({remote}): {ex.Message}");
        }
        finally
        {
            sessionCts.Cancel();
            if (streamTask is not null)
            {
                try { await streamTask.ConfigureAwait(false); } catch { }
            }
            client.Close();
            if (_activeClient?.RemoteEndpoint == remote)
            {
                _activeClient = null;
                _activeStream = null;
                ClientConnectionChanged?.Invoke(null);
            }
            _log($"[Transport] Disconnected {remote}");
        }
    }

    private PairResponseMessage AuthorizeDevice(PairRequestMessage req, string challengeHex, HelloMessage? hello)
    {
        if (req.Mode.Equals("token", StringComparison.OrdinalIgnoreCase))
        {
            var trusted = _settings.TrustedDevices.FirstOrDefault(d => d.DeviceId == req.DeviceId);
            if (trusted is not null && PairingAuthenticator.VerifyProof(trusted.DeviceToken, challengeHex, req.ProofHex))
            {
                trusted.LastSeenUtc = DateTimeOffset.UtcNow;
                if (!string.IsNullOrWhiteSpace(req.DeviceName)) trusted.DisplayName = req.DeviceName;
                _saveSettings();
                return new PairResponseMessage(true, trusted.DeviceToken, null);
            }
            return new PairResponseMessage(false, null, "Invalid or revoked device token. Re-pair with the 6-digit PIN.");
        }

        if (req.Mode.Equals("pin", StringComparison.OrdinalIgnoreCase))
        {
            if (PairingAuthenticator.VerifyProof(_currentPin, challengeHex, req.ProofHex))
            {
                var token = PairingAuthenticator.GenerateDeviceToken();
                var existing = _settings.TrustedDevices.FirstOrDefault(d => d.DeviceId == req.DeviceId);
                if (existing is null)
                {
                    existing = new TrustedDeviceRecord
                    {
                        DeviceId = req.DeviceId,
                        DisplayName = string.IsNullOrWhiteSpace(req.DeviceName) ? "Android Device" : req.DeviceName,
                        DeviceToken = token,
                        PairedAtUtc = DateTimeOffset.UtcNow
                    };
                    _settings.TrustedDevices.Add(existing);
                }
                else
                {
                    existing.DeviceToken = token;
                    existing.DisplayName = string.IsNullOrWhiteSpace(req.DeviceName) ? existing.DisplayName : req.DeviceName;
                }

                existing.LastSeenUtc = DateTimeOffset.UtcNow;
                if (hello?.Capabilities is not null)
                {
                    existing.MaxRefreshRate = hello.Capabilities.MaxRefreshRate;
                    existing.SupportsStylus = hello.Capabilities.SupportsStylus;
                    existing.SupportsPressure = hello.Capabilities.SupportsPressure;
                    existing.SupportsTilt = hello.Capabilities.SupportsTilt;
                }

                _saveSettings();
                RegeneratePin(); // Rotate PIN after successful pairing
                return new PairResponseMessage(true, token, null);
            }

            return new PairResponseMessage(false, null, "Incorrect 6-digit Pairing PIN.");
        }

        return new PairResponseMessage(false, null, "Unsupported authentication mode.");
    }

    public async Task NotifyMonitorsUpdatedAsync(CancellationToken ct = default)
    {
        var stream = _activeStream;
        if (stream is null) return;
        await SendMonitorsSyncAsync(stream, ct).ConfigureAwait(false);
    }

    private async Task SendMonitorsSyncAsync(Stream stream, CancellationToken ct)
    {
        try
        {
            var monitors = _displayService.EnumerateMonitors();
            var vdd = _displayService.CheckVirtualDisplayDriver();
            var payload = new Dictionary<string, string>
            {
                ["mode"] = _settings.DisplayMode,
                ["activeIndex"] = _settings.SelectedMonitorIndex.ToString(),
                ["vddInstalled"] = vdd.DriverInstalled.ToString().ToLowerInvariant(),
                ["vddStatus"] = vdd.DriverSummary,
                ["monitorsJson"] = JsonSerializer.Serialize(monitors, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })
            };
            var cmd = new ControlCommandMessage("monitors_sync", payload);
            await SendFrameSafeAsync(stream, ProtocolFrame.FromJson(MessageType.ControlCommand, cmd, FrameFlags.Authenticated), ct).ConfigureAwait(false);
        }
        catch { }
    }

    private void HandleControlCommand(ControlCommandMessage cmd)
    {
        switch (cmd.Command.ToLowerInvariant())
        {
            case "move_window_second_monitor":
                _inputService.ExecuteShortcutString("Win+Shift+Right");
                break;
            case "center_cursor_active_monitor":
                _inputService.InjectPointer(new PointerEventPacket(PointerAction.AbsoluteMove, PointerButton.None, 0.5f, 0.5f, 0, 0, 0), _settings);
                break;
            case "shortcut":
                if (cmd.Payload is not null && cmd.Payload.TryGetValue("keys", out var keys))
                    _inputService.ExecuteShortcutString(keys);
                break;
            case "text":
                if (cmd.Payload is not null && cmd.Payload.TryGetValue("text", out var text))
                    _inputService.InjectKeyEvent(new KeyEventMessage("text", 0, [], text));
                break;
            case "freeze":
                if (cmd.Payload is not null && cmd.Payload.TryGetValue("enabled", out var en))
                    _captureService.IsFrozen = en.Equals("true", StringComparison.OrdinalIgnoreCase);
                break;
            case "gesture":
                if (cmd.Payload is not null && cmd.Payload.TryGetValue("name", out var gname))
                {
                    switch (gname)
                    {
                        case "three_finger_up": _inputService.ExecuteShortcutString("Win+Tab"); break;
                        case "three_finger_down": _inputService.ExecuteShortcutString("Win+D"); break;
                        case "three_finger_left": _inputService.ExecuteShortcutString("Alt+Shift+Tab"); break;
                        case "three_finger_right": _inputService.ExecuteShortcutString("Alt+Tab"); break;
                        case "four_finger_left": _inputService.ExecuteShortcutString("Ctrl+Win+Left"); break;
                        case "four_finger_right": _inputService.ExecuteShortcutString("Ctrl+Win+Right"); break;
                    }
                }
                break;
            default:
                ControlCommandReceived?.Invoke(cmd);
                break;
        }
    }

    private async Task StreamVideoLoopAsync(NetworkStream stream, CancellationToken ct)
    {
        _telemetry.SetTargetFps(_settings.TargetFps);
        var sw = new Stopwatch();

        while (!ct.IsCancellationRequested)
        {
            sw.Restart();
            try
            {
                var targetFps = Math.Clamp(_settings.TargetFps, 15, 144);
                var frameBudgetMs = 1000.0 / targetFps;

                var packet = _captureService.CaptureFrame(
                    _settings.SelectedMonitorIndex,
                    _settings.MaxStreamWidth,
                    _settings.JpegQuality,
                    _settings.ShowMouseCursor);

                if (packet is not null)
                {
                    var frame = new ProtocolFrame(MessageType.VideoFrame, FrameFlags.Authenticated, packet.ToBytes());
                    await SendFrameSafeAsync(stream, frame, ct).ConfigureAwait(false);
                }

                var elapsedMs = sw.Elapsed.TotalMilliseconds;
                var remainingMs = frameBudgetMs - elapsedMs;
                if (remainingMs > 1.5)
                {
                    await Task.Delay((int)Math.Floor(remainingMs), ct).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { break; }
            catch
            {
                _telemetry.RecordDroppedFrame();
                break;
            }
        }
    }

    private async Task SendFrameSafeAsync(Stream stream, ProtocolFrame frame, CancellationToken ct)
    {
        await _sendLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await ProtocolFrame.WriteAsync(stream, frame, ct).ConfigureAwait(false);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public void Dispose()
    {
        Stop();
        _sendLock.Dispose();
    }
}
