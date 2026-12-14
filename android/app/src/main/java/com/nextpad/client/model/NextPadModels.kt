package com.nextpad.client.model

import android.content.Context
import androidx.compose.ui.graphics.Color
import org.json.JSONArray
import org.json.JSONObject
import java.util.UUID

enum class ThemeMode { SYSTEM, LIGHT, DARK }
enum class TransportMode { AUTO, USB_ONLY, WIFI_ONLY }
enum class ScreenOrientationMode(val label: String) {
    AUTO_LANDSCAPE("Auto Landscape"),
    FREE_ROTATE("Free 360°"),
    LANDSCAPE("Landscape"),
    PORTRAIT("Portrait")
}
enum class UiStyle { CLASSIC, APPLE_GLASS, ELEVATED }
enum class UiAccent(val darkColor: Long, val lightColor: Long, val label: String) {
    COBALT_BLUE(0xFF3B82F6, 0xFF2563EB, "Blue"),
    APPLE_INDIGO(0xFF6366F1, 0xFF4F46E5, "Indigo"),
    EMERALD_MINT(0xFF10B981, 0xFF059669, "Emerald"),
    ROSE_CORAL(0xFFF43F5E, 0xFFE11D48, "Rose"),
    AMBER_GOLD(0xFFF59E0B, 0xFFD97706, "Amber"),
    VIOLET_ORCHID(0xFFA855F7, 0xFF9333EA, "Violet")
}
enum class UiCorner(val dp: Int, val label: String) {
    SHARP(10, "Sharp"),
    BALANCED(18, "Balanced"),
    PILL(26, "Apple Pill")
}
enum class UiDensity(val padDp: Int, val label: String) {
    COMPACT(12, "Compact"),
    COMFORTABLE(16, "Comfortable"),
    SPACIOUS(20, "Spacious")
}

data class DeckButton(
    val id: String = UUID.randomUUID().toString().take(8),
    val label: String,
    val icon: String,
    val shortcut: String,
    val colorHex: Long = 0xFF2563EB
)

enum class DrawTool { PEN, HIGHLIGHTER, ERASER, LINE, ARROW, RECTANGLE, ELLIPSE, LASER }

data class StrokePoint(val x: Float, val y: Float, val pressure: Float = 1f)

data class DrawingStroke(
    val tool: DrawTool,
    val colorArgb: Long,
    val strokeWidth: Float,
    val points: List<StrokePoint>
)

data class DiscoveredHost(
    val hostName: String,
    val ipAddress: String,
    val port: Int,
    val version: String
)

data class ClientSettings(
    val languageCode: String = "en",
    val themeMode: ThemeMode = ThemeMode.SYSTEM,
    val uiStyle: UiStyle = UiStyle.APPLE_GLASS,
    val uiAccent: UiAccent = UiAccent.COBALT_BLUE,
    val uiCorner: UiCorner = UiCorner.BALANCED,
    val uiDensity: UiDensity = UiDensity.COMFORTABLE,
    val transportMode: TransportMode = TransportMode.AUTO,
    val lastHostIp: String = "192.168.1.100",
    val port: Int = 47620,
    val targetFps: Int = 60,
    val quality: Int = 74,
    val palmRejection: Boolean = true,
    val pressureGamma: Float = 1.0f,
    val pointerSensitivity: Float = 1.4f,
    val onboardingCompleted: Boolean = false,
    val autoCheckUpdates: Boolean = true,
    val runInBackground: Boolean = true,
    val orientationMode: ScreenOrientationMode = ScreenOrientationMode.AUTO_LANDSCAPE,
    val deviceId: String = UUID.randomUUID().toString().take(12),
    val savedToken: String = ""
)

class SettingsRepository(context: Context) {
    private val prefs = context.getSharedPreferences("nextpad_prefs", Context.MODE_PRIVATE)

    fun loadSettings(): ClientSettings {
        var devId = prefs.getString("deviceId", null)
        if (devId.isNullOrBlank()) {
            devId = "and-${UUID.randomUUID().toString().take(10)}"
            prefs.edit().putString("deviceId", devId).apply()
        }
        return ClientSettings(
            languageCode = prefs.getString("languageCode", "en") ?: "en",
            themeMode = runCatching { ThemeMode.valueOf(prefs.getString("themeMode", "SYSTEM")!!) }
                .getOrDefault(ThemeMode.SYSTEM),
            uiStyle = runCatching { UiStyle.valueOf(prefs.getString("uiStyle", "APPLE_GLASS")!!) }
                .getOrDefault(UiStyle.APPLE_GLASS),
            uiAccent = runCatching { UiAccent.valueOf(prefs.getString("uiAccent", "COBALT_BLUE")!!) }
                .getOrDefault(UiAccent.COBALT_BLUE),
            uiCorner = runCatching { UiCorner.valueOf(prefs.getString("uiCorner", "BALANCED")!!) }
                .getOrDefault(UiCorner.BALANCED),
            uiDensity = runCatching { UiDensity.valueOf(prefs.getString("uiDensity", "COMFORTABLE")!!) }
                .getOrDefault(UiDensity.COMFORTABLE),
            transportMode = runCatching { TransportMode.valueOf(prefs.getString("transportMode", "AUTO")!!) }
                .getOrDefault(TransportMode.AUTO),
            lastHostIp = prefs.getString("lastHostIp", "192.168.1.100") ?: "192.168.1.100",
            port = prefs.getInt("port", 47620),
            targetFps = prefs.getInt("targetFps", 60),
            quality = prefs.getInt("quality", 74),
            palmRejection = prefs.getBoolean("palmRejection", true),
            pressureGamma = prefs.getFloat("pressureGamma", 1.0f),
            pointerSensitivity = prefs.getFloat("pointerSensitivity", 1.4f),
            onboardingCompleted = prefs.getBoolean("onboardingCompleted", false),
            autoCheckUpdates = prefs.getBoolean("autoCheckUpdates", true),
            runInBackground = prefs.getBoolean("runInBackground", true),
            orientationMode = runCatching {
                ScreenOrientationMode.valueOf(prefs.getString("orientationMode", "AUTO_LANDSCAPE")!!)
            }.getOrDefault(ScreenOrientationMode.AUTO_LANDSCAPE),
            deviceId = devId,
            savedToken = prefs.getString("savedToken", "") ?: ""
        )
    }

    fun saveSettings(s: ClientSettings) {
        prefs.edit()
            .putString("languageCode", s.languageCode)
            .putString("themeMode", s.themeMode.name)
            .putString("uiStyle", s.uiStyle.name)
            .putString("uiAccent", s.uiAccent.name)
            .putString("uiCorner", s.uiCorner.name)
            .putString("uiDensity", s.uiDensity.name)
            .putString("transportMode", s.transportMode.name)
            .putString("lastHostIp", s.lastHostIp)
            .putInt("port", s.port)
            .putInt("targetFps", s.targetFps)
            .putInt("quality", s.quality)
            .putBoolean("palmRejection", s.palmRejection)
            .putFloat("pressureGamma", s.pressureGamma)
            .putFloat("pointerSensitivity", s.pointerSensitivity)
            .putBoolean("onboardingCompleted", s.onboardingCompleted)
            .putBoolean("autoCheckUpdates", s.autoCheckUpdates)
            .putBoolean("runInBackground", s.runInBackground)
            .putString("orientationMode", s.orientationMode.name)
            .putString("deviceId", s.deviceId)
            .putString("savedToken", s.savedToken)
            .apply()
    }

    fun loadDeckButtons(): List<DeckButton> {
        val raw = prefs.getString("deckButtons", null)
        if (raw.isNullOrBlank()) return defaultDeckButtons()
        return runCatching {
            val arr = JSONArray(raw)
            (0 until arr.length()).map { i ->
                val obj = arr.getJSONObject(i)
                DeckButton(
                    id = obj.optString("id", UUID.randomUUID().toString().take(8)),
                    label = obj.optString("label", "Action"),
                    icon = obj.optString("icon", "⚡"),
                    shortcut = obj.optString("shortcut", "Ctrl+C"),
                    colorHex = obj.optLong("colorHex", 0xFF2563EB)
                )
            }
        }.getOrElse { defaultDeckButtons() }
    }

    fun saveDeckButtons(buttons: List<DeckButton>) {
        val arr = JSONArray()
        buttons.forEach { b ->
            arr.put(
                JSONObject().apply {
                    put("id", b.id)
                    put("label", b.label)
                    put("icon", b.icon)
                    put("shortcut", b.shortcut)
                    put("colorHex", b.colorHex)
                }
            )
        }
        prefs.edit().putString("deckButtons", arr.toString()).apply()
    }

    companion object {
        fun defaultDeckButtons(): List<DeckButton> = listOf(
            DeckButton("copy", "Copy", "📋", "Ctrl+C", 0xFF2563EB),
            DeckButton("paste", "Paste", "📥", "Ctrl+V", 0xFF2563EB),
            DeckButton("undo", "Undo", "↩", "Ctrl+Z", 0xFF7C3AED),
            DeckButton("redo", "Redo", "↪", "Ctrl+Y", 0xFF7C3AED),
            DeckButton("save", "Save", "💾", "Ctrl+S", 0xFF059669),
            DeckButton("snip", "Screenshot", "📷", "Win+Shift+S", 0xFFD97706),
            DeckButton("next", "Next Slide", "▶", "Right", 0xFF0891B2),
            DeckButton("prev", "Prev Slide", "◀", "Left", 0xFF0891B2),
            DeckButton("task", "Task View", "🗂", "Win+Tab", 0xFF4F46E5),
            DeckButton("desk", "Desktop", "🖥", "Win+D", 0xFF0F766E)
        )

        val whiteboardPalette = listOf(
            Color(0xFFEF4444),
            Color(0xFF2563EB),
            Color(0xFF10B981),
            Color(0xFFF59E0B),
            Color(0xFF8B5CF6),
            Color(0xFF06B6D4),
            Color(0xFF0F172A),
            Color(0xFFFFFFFF)
        )
    }
}
