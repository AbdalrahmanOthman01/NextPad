package com.nextpad.client.model

data class LangOption(val code: String, val label: String, val isRtl: Boolean)

object StringsCatalog {
    val languages = listOf(
        LangOption("en", "English", false),
        LangOption("ar", "العربية", true),
        LangOption("fr", "Français", false),
        LangOption("es", "Español", false),
        LangOption("de", "Deutsch", false)
    )

    private val table: Map<String, Map<String, String>> = mapOf(
        "en" to mapOf(
            "nav_connect" to "Connect",
            "nav_display" to "Display",
            "nav_drawing" to "Drawing",
            "nav_touchpad" to "Touchpad",
            "nav_controls" to "Controls",
            "nav_settings" to "Settings",
            "usb_connect" to "Connect via USB (ADB)",
            "wifi_connect" to "Connect via Local Wi-Fi",
            "disconnect" to "Disconnect",
            "scan_lan" to "Scan Local Network",
            "offline_badge" to "100% Offline • USB-First",
            "pairing_title" to "Enter 6-Digit Pairing PIN",
            "pairing_desc" to "Enter the PIN shown on NEXTPAD Windows Host to authorize this device.",
            "confirm" to "Authorize",
            "cancel" to "Cancel",
            "status_connected" to "Connected",
            "status_connecting" to "Connecting...",
            "status_disconnected" to "Disconnected",
            "send_text" to "Send Text / Keyboard",
            "freeze" to "Freeze",
            "laser" to "Laser",
            "annotate" to "Annotate",
            "clear" to "Clear",
            "export_png" to "Export PNG",
            "export_pdf" to "Export PDF",
            "left_click" to "Left Click",
            "right_click" to "Right Click",
            "drag_lock" to "Drag Lock",
            "add_shortcut" to "Add Shortcut",
            "language" to "Language",
            "theme" to "Theme",
            "transport" to "Transport Mode",
            "palm_rejection" to "Palm Rejection",
            "diagnostics" to "Live Telemetry & Capabilities",
            "onboarding_title" to "Welcome to NEXTPAD",
            "onboarding_body" to "Use your Android device as a low-latency USB display, drawing tablet, whiteboard, and touchpad for Windows — completely offline.",
            "get_started" to "Get Started",
            "skip" to "Skip"
        ),
        "ar" to mapOf(
            "nav_connect" to "اتصال",
            "nav_display" to "الشاشة",
            "nav_drawing" to "الرسم",
            "nav_touchpad" to "لوحة اللمس",
            "nav_controls" to "الاختصارات",
            "nav_settings" to "الإعدادات",
            "usb_connect" to "اتصال عبر USB (ADB)",
            "wifi_connect" to "اتصال عبر Wi-Fi محلي",
            "disconnect" to "قطع الاتصال",
            "scan_lan" to "البحث في الشبكة المحلية",
            "offline_badge" to "يعمل دون إنترنت • USB أولاً",
            "pairing_title" to "أدخل رمز الاقتران (6 أرقام)",
            "pairing_desc" to "أدخل الرمز الظاهر على تطبيق NEXTPAD في ويندوز لتوثيق هذا الجهاز.",
            "confirm" to "توثيق",
            "cancel" to "إلغاء",
            "status_connected" to "متصل",
            "status_connecting" to "جاري الاتصال...",
            "status_disconnected" to "غير متصل",
            "send_text" to "إرسال نص / لوحة مفاتيح",
            "freeze" to "تجميد",
            "laser" to "ليزر",
            "annotate" to "شرح",
            "clear" to "مسح",
            "export_png" to "تصدير PNG",
            "export_pdf" to "تصدير PDF",
            "left_click" to "نقر يسار",
            "right_click" to "نقر يمين",
            "drag_lock" to "قفل السحب",
            "add_shortcut" to "إضافة اختصار",
            "language" to "اللغة",
            "theme" to "المظهر",
            "transport" to "وضع الاتصال",
            "palm_rejection" to "رفض راحة اليد",
            "diagnostics" to "الأداء والإمكانات المباشرة",
            "onboarding_title" to "مرحباً بك في NEXTPAD",
            "onboarding_body" to "استخدم جهاز أندرويد كشاشة ويندوز، لوح رسم احترافي، سبورة شرح، ولوحة لمس — بالكامل دون إنترنت.",
            "get_started" to "ابدأ الآن",
            "skip" to "تخطي"
        ),
        "fr" to mapOf(
            "nav_connect" to "Connexion",
            "nav_display" to "Écran",
            "nav_drawing" to "Dessin",
            "nav_touchpad" to "Pavé",
            "nav_controls" to "Contrôles",
            "nav_settings" to "Paramètres",
            "usb_connect" to "Connexion USB (ADB)",
            "wifi_connect" to "Connexion Wi-Fi local",
            "disconnect" to "Déconnecter",
            "language" to "Langue",
            "theme" to "Thème"
        ),
        "es" to mapOf(
            "nav_connect" to "Conectar",
            "nav_display" to "Pantalla",
            "nav_drawing" to "Dibujo",
            "nav_touchpad" to "Panel",
            "nav_controls" to "Controles",
            "nav_settings" to "Ajustes",
            "usb_connect" to "Conectar por USB (ADB)",
            "wifi_connect" to "Conectar por Wi-Fi local",
            "disconnect" to "Desconectar",
            "language" to "Idioma",
            "theme" to "Tema"
        ),
        "de" to mapOf(
            "nav_connect" to "Verbinden",
            "nav_display" to "Anzeige",
            "nav_drawing" to "Zeichnen",
            "nav_touchpad" to "Touchpad",
            "nav_controls" to "Steuerung",
            "nav_settings" to "Einstellungen",
            "usb_connect" to "Per USB verbinden (ADB)",
            "wifi_connect" to "Per WLAN verbinden",
            "disconnect" to "Trennen",
            "language" to "Sprache",
            "theme" to "Design"
        )
    )

    fun isRtl(lang: String): Boolean =
        languages.firstOrNull { it.code.equals(lang, ignoreCase = true) }?.isRtl ?: false

    fun t(lang: String, key: String): String =
        table[lang]?.get(key) ?: table["en"]?.get(key) ?: key
}
