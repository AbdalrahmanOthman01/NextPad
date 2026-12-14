namespace NextPad.Core.Localization;

public sealed record LanguageOption(string Code, string NativeName, bool IsRtl);

public static class LocalizationCatalog
{
    public static readonly IReadOnlyList<LanguageOption> SupportedLanguages =
    [
        new("en", "English", false),
        new("ar", "العربية", true),
        new("fr", "Français", false),
        new("es", "Español", false),
        new("de", "Deutsch", false)
    ];

    private static readonly Dictionary<string, Dictionary<string, string>> Strings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = new()
        {
            ["AppTitle"] = "NEXTPAD",
            ["AppSubtitle"] = "Interactive Display, Graphics Tablet & Touchpad",
            ["NavHome"] = "Home",
            ["NavDevices"] = "Devices",
            ["NavDisplay"] = "Display",
            ["NavInput"] = "Input",
            ["NavDrawing"] = "Drawing",
            ["NavControlDeck"] = "Control Deck",
            ["NavPerformance"] = "Performance",
            ["NavSettings"] = "Settings",
            ["NavHelp"] = "Help",
            ["StatusConnected"] = "Connected",
            ["StatusWaiting"] = "Waiting for Device",
            ["StatusDisconnected"] = "Disconnected",
            ["PairingPin"] = "Pairing PIN",
            ["RegeneratePin"] = "New PIN",
            ["StartHost"] = "Start Host",
            ["StopHost"] = "Stop Host",
            ["UsbStatus"] = "USB / ADB Tunnel",
            ["WifiStatus"] = "Local Wi-Fi",
            ["VirtualDisplay"] = "Virtual Display Driver",
            ["OfflineReady"] = "100% Offline Ready",
            ["MirrorMode"] = "Screen Mirroring",
            ["ExtendedMode"] = "Second Monitor (Extended)",
            ["EnableSecondMonitor"] = "Enable Second Monitor (Extend)",
            ["MoveWindowToSecond"] = "Send Window → 2nd Monitor",
            ["TargetFps"] = "Target Refresh Rate",
            ["QualityPreset"] = "Quality Preset",
            ["MonitorSelect"] = "Active Monitor",
            ["RefreshMonitors"] = "Refresh Monitors",
            ["StylusSettings"] = "Stylus & Digital Ink",
            ["ShowMouseCursor"] = "Show Windows mouse cursor on Android screen",
            ["PalmRejection"] = "Palm Rejection",
            ["PressureGamma"] = "Pressure Curve Gamma",
            ["InputSmoothing"] = "Input Smoothing",
            ["PointerSensitivity"] = "Pointer Sensitivity",
            ["ToggleOverlay"] = "Toggle Desktop Annotation Overlay",
            ["ClearOverlay"] = "Clear Annotations",
            ["AddShortcut"] = "Add Button",
            ["ExportProfile"] = "Export JSON",
            ["ImportProfile"] = "Import JSON",
            ["Language"] = "Language",
            ["Theme"] = "Appearance Theme",
            ["ThemeSystem"] = "System",
            ["ThemeLight"] = "Light",
            ["ThemeDark"] = "Dark",
            ["TransportMode"] = "Connection Transport",
            ["TransportAuto"] = "Automatic (USB + Local Wi-Fi)",
            ["TransportUsbOnly"] = "USB Only (No LAN Ports)",
            ["TransportWifiOnly"] = "Local Wi-Fi Only",
            ["ClipboardSync"] = "Offline Clipboard Sync",
            ["RunOnboarding"] = "Launch Setup Wizard",
            ["TrustedDevices"] = "Trusted Devices",
            ["RemoveDevice"] = "Remove",
            ["NoDevices"] = "No paired devices yet. Connect Android via USB or Wi-Fi and enter the 6-digit PIN.",
            ["DiagnosticsLogs"] = "Diagnostics & Live Telemetry",
            ["ClearLogs"] = "Clear Logs",
            ["OnboardingTitle"] = "Welcome to NEXTPAD",
            ["OnboardingBody"] = "Turn your Android phone or tablet into a low-latency USB display, drawing tablet, whiteboard, and touchpad — 100% offline.",
            ["OnboardingStep1"] = "1. Connect Android via USB cable (enable USB Debugging) or join the same local Wi-Fi.",
            ["OnboardingStep2"] = "2. Open NextPad on Android and enter the 6-digit Pairing PIN shown on Home.",
            ["OnboardingStep3"] = "3. Choose Mirroring or install the optional Virtual Display Driver for Extended Desktop.",
            ["GetStarted"] = "Get Started",
            ["Skip"] = "Skip",
            ["UpdatesTitle"] = "Updates & Update History",
            ["CheckUpdates"] = "Check for Updates",
            ["AcceptUpdate"] = "Accept & Install Update",
            ["AutoCheckUpdates"] = "Check GitHub for updates on startup (when online)",
            ["AutoInstallIddCx"] = "Automatically check & install IddCx Virtual Display Driver on startup",
            ["RunInBackground"] = "Keep running in System Tray when window is closed",
            ["StartWithWindows"] = "Start minimized in background with Windows",
            ["ExitApp"] = "Exit NEXTPAD",
            ["InstallIddCx"] = "Install IddCx Driver",
            ["UninstallIddCx"] = "Uninstall IddCx Driver",
            ["UpdateHistory"] = "Update History"
        },
        ["ar"] = new()
        {
            ["AppTitle"] = "NEXTPAD",
            ["AppSubtitle"] = "شاشة تفاعلية ولوح رسم ولوحة لمس متكاملة",
            ["NavHome"] = "الرئيسية",
            ["NavDevices"] = "الأجهزة",
            ["NavDisplay"] = "الشاشة",
            ["NavInput"] = "الإدخال",
            ["NavDrawing"] = "الرسم والشرح",
            ["NavControlDeck"] = "لوحة الاختصارات",
            ["NavPerformance"] = "الأداء",
            ["NavSettings"] = "الإعدادات",
            ["NavHelp"] = "المساعدة",
            ["StatusConnected"] = "متصل",
            ["StatusWaiting"] = "بانتظار اتصال جهاز",
            ["StatusDisconnected"] = "غير متصل",
            ["PairingPin"] = "رمز الاقتران",
            ["RegeneratePin"] = "رمز جديد",
            ["StartHost"] = "تشغيل المضيف",
            ["StopHost"] = "إيقاف المضيف",
            ["UsbStatus"] = "اتصال USB / ADB",
            ["WifiStatus"] = "شبكة Wi-Fi المحلية",
            ["VirtualDisplay"] = "تعريف الشاشة الافتراضية",
            ["OfflineReady"] = "يعمل بالكامل دون إنترنت",
            ["MirrorMode"] = "عكس الشاشة",
            ["ExtendedMode"] = "شاشة ثانية (توسيع سطح المكتب)",
            ["EnableSecondMonitor"] = "تفعيل الشاشة الثانية (توسيع)",
            ["MoveWindowToSecond"] = "نقل النافذة ← الشاشة الثانية",
            ["TargetFps"] = "معدل التحديث المستهدف",
            ["QualityPreset"] = "جودة البث",
            ["MonitorSelect"] = "الشاشة النشطة",
            ["RefreshMonitors"] = "تحديث الشاشات",
            ["StylusSettings"] = "القلم والحبر الرقمي",
            ["ShowMouseCursor"] = "إظهار مؤشر الفأرة على شاشة أندرويد",
            ["PalmRejection"] = "رفض راحة اليد",
            ["PressureGamma"] = "منحنى حساسية الضغط",
            ["InputSmoothing"] = "تنعيم الخطوط",
            ["PointerSensitivity"] = "حساسية المؤشر",
            ["ToggleOverlay"] = "تفعيل طبقة الشرح على الشاشة",
            ["ClearOverlay"] = "مسح الرسومات",
            ["AddShortcut"] = "إضافة زر",
            ["ExportProfile"] = "تصدير JSON",
            ["ImportProfile"] = "استيراد JSON",
            ["Language"] = "اللغة",
            ["Theme"] = "المظهر",
            ["ThemeSystem"] = "النظام",
            ["ThemeLight"] = "فاتح",
            ["ThemeDark"] = "داكن",
            ["TransportMode"] = "وضع الاتصال",
            ["TransportAuto"] = "تلقائي (USB + Wi-Fi محلي)",
            ["TransportUsbOnly"] = "USB فقط (إغلاق منافذ الشبكة)",
            ["TransportWifiOnly"] = "Wi-Fi محلي فقط",
            ["ClipboardSync"] = "مزامنة الحافظة دون إنترنت",
            ["RunOnboarding"] = "تشغيل معالج الإعداد",
            ["TrustedDevices"] = "الأجهزة الموثوقة",
            ["RemoveDevice"] = "إزالة",
            ["NoDevices"] = "لا توجد أجهزة مقترنة بعد. صل هاتف أندرويد عبر USB أو Wi-Fi وأدخل رمز الاقتران.",
            ["DiagnosticsLogs"] = "التشخيص وإحصائيات الأداء المباشرة",
            ["ClearLogs"] = "مسح السجل",
            ["OnboardingTitle"] = "مرحباً بك في NEXTPAD",
            ["OnboardingBody"] = "حوّل هاتفك أو جهازك اللوحي بنظام أندرويد إلى شاشة ثانية، لوح رسم احترافي، سبورة شرح، ولوحة لمس — دون الحاجة للإنترنت.",
            ["OnboardingStep1"] = "١. صل جهاز أندرويد بكابل USB (مع تفعيل تصحيح أخطاء USB) أو اتصل بنفس شبكة Wi-Fi.",
            ["OnboardingStep2"] = "٢. افتح تطبيق NextPad على أندرويد وأدخل رمز الاقتران المكوّن من ٦ أرقام.",
            ["OnboardingStep3"] = "٣. اختر عكس الشاشة أو ثبّت تعريف الشاشة الافتراضية لتوسيع سطح المكتب.",
            ["GetStarted"] = "ابدأ الآن",
            ["Skip"] = "تخطي",
            ["UpdatesTitle"] = "التحديثات وسجل الإصدارات",
            ["CheckUpdates"] = "التحقق من التحديثات",
            ["AcceptUpdate"] = "قبول وتثبيت التحديث",
            ["AutoCheckUpdates"] = "التحقق من تحديثات GitHub عند التشغيل (عند توفر الإنترنت)",
            ["AutoInstallIddCx"] = "فحص وتثبيت تعريف الشاشة الافتراضية (IddCx) تلقائياً عند التشغيل",
            ["RunInBackground"] = "الاستمرار في العمل بالخلفية (شريط المهام) عند إغلاق النافذة",
            ["StartWithWindows"] = "التشغيل تلقائياً في الخلفية مع بدء ويندوز",
            ["ExitApp"] = "إنهاء NEXTPAD بالكامل",
            ["InstallIddCx"] = "تثبيت تعريف IddCx",
            ["UninstallIddCx"] = "إزالة تعريف IddCx",
            ["UpdateHistory"] = "سجل التحديثات"
        },
        ["fr"] = new()
        {
            ["AppTitle"] = "NEXTPAD",
            ["AppSubtitle"] = "Écran interactif, tablette graphique et pavé tactile",
            ["NavHome"] = "Accueil",
            ["NavDevices"] = "Appareils",
            ["NavDisplay"] = "Affichage",
            ["NavInput"] = "Entrée",
            ["NavDrawing"] = "Dessin",
            ["NavControlDeck"] = "Panneau de contrôle",
            ["NavPerformance"] = "Performance",
            ["NavSettings"] = "Paramètres",
            ["NavHelp"] = "Aide",
            ["StatusConnected"] = "Connecté",
            ["StatusWaiting"] = "En attente d'un appareil",
            ["StatusDisconnected"] = "Déconnecté",
            ["PairingPin"] = "Code PIN",
            ["RegeneratePin"] = "Nouveau PIN",
            ["StartHost"] = "Démarrer",
            ["StopHost"] = "Arrêter",
            ["Language"] = "Langue",
            ["Theme"] = "Thème"
        },
        ["es"] = new()
        {
            ["AppTitle"] = "NEXTPAD",
            ["AppSubtitle"] = "Pantalla interactiva, tableta gráfica y panel táctil",
            ["NavHome"] = "Inicio",
            ["NavDevices"] = "Dispositivos",
            ["NavDisplay"] = "Pantalla",
            ["NavInput"] = "Entrada",
            ["NavDrawing"] = "Dibujo",
            ["NavControlDeck"] = "Panel de control",
            ["NavPerformance"] = "Rendimiento",
            ["NavSettings"] = "Configuración",
            ["NavHelp"] = "Ayuda",
            ["StatusConnected"] = "Conectado",
            ["StatusWaiting"] = "Esperando dispositivo",
            ["StatusDisconnected"] = "Desconectado",
            ["PairingPin"] = "PIN de emparejamiento",
            ["RegeneratePin"] = "Nuevo PIN",
            ["StartHost"] = "Iniciar",
            ["StopHost"] = "Detener",
            ["Language"] = "Idioma",
            ["Theme"] = "Tema"
        },
        ["de"] = new()
        {
            ["AppTitle"] = "NEXTPAD",
            ["AppSubtitle"] = "Interaktives Display, Grafiktablett & Touchpad",
            ["NavHome"] = "Start",
            ["NavDevices"] = "Geräte",
            ["NavDisplay"] = "Anzeige",
            ["NavInput"] = "Eingabe",
            ["NavDrawing"] = "Zeichnen",
            ["NavControlDeck"] = "Steuerungsdeck",
            ["NavPerformance"] = "Leistung",
            ["NavSettings"] = "Einstellungen",
            ["NavHelp"] = "Hilfe",
            ["StatusConnected"] = "Verbunden",
            ["StatusWaiting"] = "Warte auf Gerät",
            ["StatusDisconnected"] = "Getrennt",
            ["PairingPin"] = "Kopplungs-PIN",
            ["RegeneratePin"] = "Neue PIN",
            ["StartHost"] = "Starten",
            ["StopHost"] = "Stoppen",
            ["Language"] = "Sprache",
            ["Theme"] = "Design"
        }
    };

    public static bool IsRtl(string languageCode) =>
        SupportedLanguages.FirstOrDefault(l => l.Code.Equals(languageCode, StringComparison.OrdinalIgnoreCase))?.IsRtl ?? false;

    public static string Get(string languageCode, string key)
    {
        if (Strings.TryGetValue(languageCode, out var dict) && dict.TryGetValue(key, out var val))
            return val;

        if (Strings["en"].TryGetValue(key, out var fallback))
            return fallback;

        return key;
    }

    public static IReadOnlyDictionary<string, string> GetAllResolved(string languageCode)
    {
        var result = new Dictionary<string, string>(Strings["en"], StringComparer.OrdinalIgnoreCase);
        if (Strings.TryGetValue(languageCode, out var localized))
        {
            foreach (var kv in localized)
                result[kv.Key] = kv.Value;
        }
        return result;
    }
}
