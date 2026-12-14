using NextPad.Core.Input;
using NextPad.Core.Localization;
using NextPad.Core.Models;
using NextPad.Core.Protocol;
using NextPad.Core.Security;
using NextPad.Core.Services;
using NextPad.Core.Updates;
using Xunit;

namespace NextPad.Tests;

public sealed class CoreTests
{
    [Fact]
    public async Task ProtocolFrame_RoundTripJson_PreservesPayloadAndType()
    {
        var hello = new HelloMessage(
            "dev-123",
            "Galaxy Tab S9",
            "android",
            "1.0.0",
            new DeviceCapabilitiesDto(120, true, true, true, true, 2560, 1600, "usb"));

        var frame = ProtocolFrame.FromJson(MessageType.Hello, hello, FrameFlags.None);
        using var ms = new MemoryStream();
        await ProtocolFrame.WriteAsync(ms, frame);
        ms.Position = 0;

        var parsed = await ProtocolFrame.ReadAsync(ms);
        Assert.NotNull(parsed);
        Assert.Equal(MessageType.Hello, parsed!.Type);

        var decoded = parsed.ReadJson<HelloMessage>();
        Assert.NotNull(decoded);
        Assert.Equal("Galaxy Tab S9", decoded!.DeviceName);
        Assert.Equal(120, decoded.Capabilities.MaxRefreshRate);
        Assert.True(decoded.Capabilities.SupportsPressure);
    }

    [Fact]
    public async Task ProtocolFrame_OversizedPayloadHeader_ThrowsInvalidDataException()
    {
        var badHeader = new byte[12];
        ProtocolConstants.Magic.CopyTo(badHeader, 0);
        badHeader[4] = ProtocolConstants.Version;
        badHeader[5] = (byte)MessageType.VideoFrame;
        // Write 32 MiB length (exceeds 16 MiB cap)
        BitConverter.GetBytes(32u * 1024u * 1024u).CopyTo(badHeader, 8);

        using var ms = new MemoryStream(badHeader);
        await Assert.ThrowsAsync<InvalidDataException>(() => ProtocolFrame.ReadAsync(ms));
    }

    [Fact]
    public void BinaryPackets_StylusAndPointerAndVideo_RoundTripExactValues()
    {
        var stylus = new StylusEventPacket(
            StylusAction.Move,
            StylusToolType.Pen,
            1,
            0.42f,
            0.73f,
            0.85f,
            -12.5f,
            18.25f,
            90f,
            7,
            StylusCapabilityFlags.PressureSupported | StylusCapabilityFlags.TiltSupported);

        var parsedStylus = StylusEventPacket.Parse(stylus.ToBytes());
        Assert.Equal(stylus, parsedStylus);

        var ptr = new PointerEventPacket(PointerAction.VerticalScroll, PointerButton.None, 0.5f, 0.5f, 1.5f, -2.5f, 3.0f);
        var parsedPtr = PointerEventPacket.Parse(ptr.ToBytes());
        Assert.Equal(ptr, parsedPtr);

        var vid = new VideoFramePacket(123456789L, 42u, 1920, 1080, VideoCodec.Jpeg, 1, [0xFF, 0xD8, 0xFF, 0xD9]);
        var parsedVid = VideoFramePacket.Parse(vid.ToBytes());
        Assert.Equal(vid.SequenceNumber, parsedVid.SequenceNumber);
        Assert.Equal(vid.Width, parsedVid.Width);
        Assert.Equal(vid.EncodedData, parsedVid.EncodedData);
    }

    [Fact]
    public void PairingAuthenticator_HmacChallengeVerification_WorksAndRejectsTampering()
    {
        var pin = PairingAuthenticator.GeneratePairingPin();
        Assert.Equal(6, pin.Length);

        var challenge = PairingAuthenticator.GenerateChallengeHex();
        var proof = PairingAuthenticator.ComputeProofHex(pin, challenge);

        Assert.True(PairingAuthenticator.VerifyProof(pin, challenge, proof));
        Assert.False(PairingAuthenticator.VerifyProof("999999", challenge, proof));
        Assert.False(PairingAuthenticator.VerifyProof(pin, challenge, "deadbeef"));
    }

    [Fact]
    public void CoordinateMapper_ClampsRotatesAndShapesPressure()
    {
        var bounds = new MonitorBounds(1920, 0, 1920, 1080);

        // Out-of-bounds clamping
        var (xMin, yMin) = CoordinateMapper.MapNormalizedToMonitor(-0.5f, -1f, bounds);
        Assert.Equal(1920, xMin);
        Assert.Equal(0, yMin);

        var (xMax, yMax) = CoordinateMapper.MapNormalizedToMonitor(1.5f, 2f, bounds);
        Assert.Equal(1920 + 1919, xMax);
        Assert.Equal(1079, yMax);

        // 90 degree rotation: (0, 0) -> (1, 0)
        var (rx, ry) = CoordinateMapper.MapNormalizedToMonitor(0f, 0f, bounds, new CalibrationProfile(RotationDegrees: 90));
        Assert.Equal(1920 + 1919, rx);
        Assert.Equal(0, ry);

        // Pressure curve deadzone & gamma
        var cfg = new PressureCurveConfig(Gamma: 2.0f, Deadzone: 0.05f, MaxPressure: 1.0f);
        Assert.Equal(0f, CoordinateMapper.ApplyPressureCurve(0.03f, cfg));
        Assert.Equal(1f, CoordinateMapper.ApplyPressureCurve(1.0f, cfg));
        var mid = CoordinateMapper.ApplyPressureCurve(0.525f, cfg);
        Assert.InRange(mid, 0.24f, 0.26f); // 0.5^2 = 0.25
    }

    [Fact]
    public void LocalizationCatalog_ArabicIsRtlAndEnglishIsLtrWithFallback()
    {
        Assert.True(LocalizationCatalog.IsRtl("ar"));
        Assert.False(LocalizationCatalog.IsRtl("en"));
        Assert.False(LocalizationCatalog.IsRtl("fr"));

        Assert.Equal("الرئيسية", LocalizationCatalog.Get("ar", "NavHome"));
        Assert.Equal("Home", LocalizationCatalog.Get("en", "NavHome"));
        // Fallback for non-translated key in French returns English
        Assert.Equal("100% Offline Ready", LocalizationCatalog.Get("fr", "OfflineReady"));
    }

    [Fact]
    public void JsonStore_AtomicSaveLoadAndCorruptRecovery()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"nextpad-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var path = Path.Combine(tempDir, "settings.json");
            var store = new JsonStore<AppSettings>(path);
            var settings = new AppSettings { LanguageCode = "ar", TargetFps = 120, TransportMode = TransportModePreference.UsbOnly };
            store.Save(settings);

            var reloaded = store.Load();
            Assert.Equal("ar", reloaded.LanguageCode);
            Assert.Equal(120, reloaded.TargetFps);
            Assert.Equal(TransportModePreference.UsbOnly, reloaded.TransportMode);

            // Simulate corruption
            File.WriteAllText(path, "{ broken json");
            var recovered = store.Load();
            Assert.NotNull(recovered);
            Assert.Equal("en", recovered.LanguageCode);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void UpdateLogic_VersionComparisonUrlAllowlistAndReleaseParsing()
    {
        Assert.True(UpdateLogic.IsNewerVersion("v1.1.0", "1.0.0"));
        Assert.True(UpdateLogic.IsNewerVersion("2.0.0", "1.9.9"));
        Assert.False(UpdateLogic.IsNewerVersion("v1.1.0", "1.1.0"));
        Assert.False(UpdateLogic.IsNewerVersion("1.0.0", "1.1.0"));

        Assert.True(UpdateLogic.IsTrustedDownloadUrl("https://github.com/AbdalrahmanOthman01/NextPad/releases/download/v1.1.0/NextPad.exe"));
        Assert.False(UpdateLogic.IsTrustedDownloadUrl("http://github.com/AbdalrahmanOthman01/NextPad/releases/download/v1.1.0/NextPad.exe"));
        Assert.False(UpdateLogic.IsTrustedDownloadUrl("https://evil.example.com/NextPad.exe"));

        const string sampleJson = """
        [
          {
            "tag_name": "v1.2.0",
            "name": "NEXTPAD v1.2.0",
            "body": "Performance improvements",
            "draft": false,
            "published_at": "2026-12-15T10:00:00Z",
            "html_url": "https://github.com/AbdalrahmanOthman01/NextPad/releases/tag/v1.2.0",
            "assets": [
              {
                "name": "NextPad.exe",
                "size": 75000000,
                "browser_download_url": "https://github.com/AbdalrahmanOthman01/NextPad/releases/download/v1.2.0/NextPad.exe"
              },
              {
                "name": "NextPad.apk",
                "size": 40000000,
                "browser_download_url": "https://github.com/AbdalrahmanOthman01/NextPad/releases/download/v1.2.0/NextPad.apk"
              }
            ]
          },
          {
            "tag_name": "v9.9.9-draft",
            "draft": true,
            "assets": []
          }
        ]
        """;

        var parsed = UpdateLogic.ParseGitHubReleasesJson(sampleJson);
        Assert.Single(parsed);
        Assert.Equal("1.2.0", parsed[0].Version);
        Assert.NotNull(parsed[0].WindowsAssetUrl);
        Assert.NotNull(parsed[0].AndroidAssetUrl);
    }

    [Fact]
    public void IddCxLogic_ParsesDriverOnlyAssetValidatesUrlAndDetectsPnpOutput()
    {
        Assert.True(IddCxLogic.IsTrustedDriverUrl("https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/26.12.3/VirtualDisplayDriver-x64.Driver.Only.zip"));
        Assert.False(IddCxLogic.IsTrustedDriverUrl("http://evil.example.com/driver.zip"));

        const string releaseJson = """
        {
          "tag_name": "26.12.3",
          "assets": [
            {
              "name": "VirtualDisplayDriver-ARM64.Driver.Only.zip",
              "size": 186428,
              "browser_download_url": "https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/26.12.3/VirtualDisplayDriver-ARM64.Driver.Only.zip"
            },
            {
              "name": "VirtualDisplayDriver-x64.Driver.Only.zip",
              "size": 189381,
              "browser_download_url": "https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/26.12.3/VirtualDisplayDriver-x64.Driver.Only.zip"
            }
          ]
        }
        """;

        var x64 = IddCxLogic.ParseLatestDriverZipAsset(releaseJson, isArm64: false);
        Assert.NotNull(x64);
        Assert.Equal("VirtualDisplayDriver-x64.Driver.Only.zip", x64!.AssetName);

        var arm = IddCxLogic.ParseLatestDriverZipAsset(releaseJson, isArm64: true);
        Assert.NotNull(arm);
        Assert.Equal("VirtualDisplayDriver-ARM64.Driver.Only.zip", arm!.AssetName);

        Assert.True(IddCxLogic.DetectIddCxInPnpOutput("Original Name : mttvdd.inf"));
        Assert.True(IddCxLogic.DetectIddCxInPnpOutput("Original Name : nextpadidd.inf"));
        Assert.False(IddCxLogic.DetectIddCxInPnpOutput("Original Name : nv_dispi.inf"));

        const string pnpDevicesStarted = """
        Microsoft PnP Utility

        Instance ID:                PCI\VEN_10DE&DEV_28E1\4&15fa3395&0&0008
        Device Description:         NVIDIA GeForce RTX 4050 Laptop GPU
        Manufacturer Name:          NVIDIA
        Status:                     Started

        Instance ID:                ROOT\DISPLAY\0000
        Device Description:         Virtual Display Driver
        Class Name:                 Display
        Manufacturer Name:          MikeTheTech
        Status:                     Started
        Driver Name:                oem323.inf
        """;

        var startedDev = IddCxLogic.FindMttVddDevice(pnpDevicesStarted);
        Assert.NotNull(startedDev);
        Assert.Equal(@"ROOT\DISPLAY\0000", startedDev!.InstanceId);
        Assert.True(startedDev.IsEnabled);

        var disabledDev = IddCxLogic.FindMttVddDevice(pnpDevicesStarted.Replace("Status:                     Started", "Status:                     Disabled"));
        Assert.NotNull(disabledDev);
        Assert.False(disabledDev!.IsEnabled);

        const string onlyPhysicalGpus = """
        Instance ID:                PCI\VEN_8086&DEV_A7A8\3&11583659&0&10
        Device Description:         Intel(R) UHD Graphics
        Manufacturer Name:          Intel Corporation
        Status:                     Started
        """;
        Assert.Null(IddCxLogic.FindMttVddDevice(onlyPhysicalGpus));
    }

    [Fact]
    public void BackgroundModeSettings_DefaultsAndLocalizationWork()
    {
        var defaults = new AppSettings();
        Assert.True(defaults.RunInBackgroundOnClose);
        Assert.True(defaults.ShowMouseCursor);
        Assert.False(defaults.StartWithWindows);
        Assert.NotEqual("ShowMouseCursor", LocalizationCatalog.Get("ar", "ShowMouseCursor"));
        Assert.NotEqual("RunInBackground", LocalizationCatalog.Get("en", "RunInBackground"));
        Assert.NotEqual("RunInBackground", LocalizationCatalog.Get("ar", "RunInBackground"));
        Assert.NotEqual("ExitApp", LocalizationCatalog.Get("ar", "ExitApp"));
    }

    [Fact]
    public void SecondMonitor_NegativeAndOffsetVirtualDesktopMapping_IsAccurate()
    {
        // Secondary monitor placed to the LEFT of primary (negative X coordinates)
        var leftSecond = new MonitorBounds(-1920, 0, 1920, 1080);
        var (cx, cy) = CoordinateMapper.MapNormalizedToMonitor(0.5f, 0.5f, leftSecond);
        Assert.InRange(cx, -961, -959);
        Assert.InRange(cy, 539, 541);

        // Secondary monitor placed BELOW primary
        var belowSecond = new MonitorBounds(0, 1080, 2560, 1440);
        var (bx, by) = CoordinateMapper.MapNormalizedToMonitor(1.0f, 1.0f, belowSecond);
        Assert.Equal(2559, bx);
        Assert.Equal(1080 + 1439, by);

        Assert.Equal("Enable Second Monitor (Extend)", LocalizationCatalog.Get("en", "EnableSecondMonitor"));
        Assert.NotEqual("EnableSecondMonitor", LocalizationCatalog.Get("ar", "EnableSecondMonitor"));
    }

    [Fact]
    public void UiCustomization_AppleGlassAccentsCornersAndDensityPersistCleanly()
    {
        var defaults = new AppSettings();
        Assert.Equal(UiStylePreference.AppleGlass, defaults.UiStyle);
        Assert.Equal(UiAccentPreference.CobaltBlue, defaults.Accent);
        Assert.Equal(UiCornerPreference.Balanced, defaults.CornerStyle);
        Assert.Equal(UiDensityPreference.Comfortable, defaults.Density);

        Assert.Equal("Customize Your UI", LocalizationCatalog.Get("en", "CustomizeUi"));
        Assert.NotEqual("CustomizeUi", LocalizationCatalog.Get("ar", "CustomizeUi"));

        // About & Developers section localization (EN & AR)
        Assert.Equal("About", LocalizationCatalog.Get("en", "NavAbout"));
        Assert.NotEqual("NavAbout", LocalizationCatalog.Get("ar", "NavAbout"));
        Assert.NotEqual("AboutTitle", LocalizationCatalog.Get("en", "AboutTitle"));
        Assert.NotEqual("AboutTitle", LocalizationCatalog.Get("ar", "AboutTitle"));
        Assert.NotEqual("Dev1Role", LocalizationCatalog.Get("ar", "Dev1Role"));
        Assert.NotEqual("Dev2Role", LocalizationCatalog.Get("ar", "Dev2Role"));
    }
}
