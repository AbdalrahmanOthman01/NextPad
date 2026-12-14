package com.nextpad.client.update

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Environment
import android.provider.Settings
import androidx.core.content.FileProvider
import com.nextpad.client.protocol.ProtocolConstants
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.io.FileInputStream
import java.io.FileOutputStream
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL

data class ReleaseHistoryItem(
    val tagName: String,
    val version: String,
    val title: String,
    val releaseNotes: String,
    val publishedAt: String,
    val htmlUrl: String,
    val apkUrl: String?,
    val apkSizeBytes: Long
)

data class UpdateCheckOutcome(
    val succeeded: Boolean,
    val updateAvailable: Boolean,
    val currentVersion: String,
    val latestRelease: ReleaseHistoryItem?,
    val history: List<ReleaseHistoryItem>,
    val statusMessage: String
)

object UpdateLogic {
    const val REPO_OWNER = "AbdalrahmanOthman01"
    const val REPO_NAME = "NextPad"
    const val RELEASES_API_URL = "https://api.github.com/repos/$REPO_OWNER/$REPO_NAME/releases?per_page=20"

    private val allowedPrefixes = listOf(
        "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/",
        "https://objects.githubusercontent.com/",
        "https://release-assets.githubusercontent.com/",
        "https://github-releases.githubusercontent.com/"
    )

    fun normalizeVersion(raw: String?): String {
        if (raw.isNullOrBlank()) return "0.0.0"
        var s = raw.trim()
        if (s.startsWith("v", ignoreCase = true)) s = s.substring(1)
        val dash = s.indexOf('-')
        if (dash >= 0) s = s.substring(0, dash)
        return s
    }

    fun parseSemVer(raw: String?): Triple<Int, Int, Int> {
        val parts = normalizeVersion(raw).split('.')
        val major = parts.getOrNull(0)?.toIntOrNull() ?: 0
        val minor = parts.getOrNull(1)?.toIntOrNull() ?: 0
        val patch = parts.getOrNull(2)?.toIntOrNull() ?: 0
        return Triple(major, minor, patch)
    }

    fun isNewerVersion(candidateRaw: String, currentRaw: String): Boolean {
        val (cMaj, cMin, cPat) = parseSemVer(candidateRaw)
        val (curMaj, curMin, curPat) = parseSemVer(currentRaw)
        if (cMaj != curMaj) return cMaj > curMaj
        if (cMin != curMin) return cMin > curMin
        return cPat > curPat
    }

    fun isTrustedDownloadUrl(url: String?): Boolean {
        if (url.isNullOrBlank()) return false
        return allowedPrefixes.any { url.startsWith(it, ignoreCase = true) }
    }

    fun parseGitHubReleasesJson(json: String): List<ReleaseHistoryItem> {
        val arr = JSONArray(json)
        val result = mutableListOf<ReleaseHistoryItem>()
        for (i in 0 until arr.length()) {
            val obj = arr.getJSONObject(i)
            if (obj.optBoolean("draft", false)) continue

            val tag = obj.optString("tag_name", "")
            val title = obj.optString("name", tag).ifBlank { tag }
            val body = obj.optString("body", "").ifBlank { "Bug fixes and improvements." }
            val published = obj.optString("published_at", "").take(10)
            val htmlUrl = obj.optString("html_url", "")

            var apkUrl: String? = null
            var apkSize = 0L
            val assets = obj.optJSONArray("assets")
            if (assets != null) {
                for (j in 0 until assets.length()) {
                    val asset = assets.getJSONObject(j)
                    val name = asset.optString("name", "")
                    val url = asset.optString("browser_download_url", "")
                    if (name.endsWith(".apk", ignoreCase = true) && isTrustedDownloadUrl(url)) {
                        apkUrl = url
                        apkSize = asset.optLong("size", 0L)
                        break
                    }
                }
            }

            result.add(
                ReleaseHistoryItem(
                    tagName = tag,
                    version = normalizeVersion(tag),
                    title = title,
                    releaseNotes = body,
                    publishedAt = published,
                    htmlUrl = htmlUrl,
                    apkUrl = apkUrl,
                    apkSizeBytes = apkSize
                )
            )
        }
        return result
    }

    fun defaultOfflineHistory(): List<ReleaseHistoryItem> = listOf(
        ReleaseHistoryItem(
            tagName = "v1.7.3",
            version = "1.7.3",
            title = "NEXTPAD v1.7.3 — Smart Mode-Linked Virtual Display",
            releaseNotes = "• Switching to 2nd Screen mode automatically starts the MTT Virtual Display Adapter on Windows\n• Switching to Mirror mode (or exiting NEXTPAD) automatically closes the virtual display adapter cleanly",
            publishedAt = "2026-12-14",
            htmlUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/tag/v1.7.3",
            apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/v1.7.3/NextPad.apk",
            apkSizeBytes = 0L
        ),
        ReleaseHistoryItem(
            tagName = "v1.7.2",
            version = "1.7.2",
            title = "NEXTPAD v1.7.2 — Synchronized Versions & Reliable In-App Updater",
            releaseNotes = "• Synchronized Windows EXE & Android APK to v1.7.2 (fixes infinite false update prompt)\n• Hardened Windows self-updater with 24-retry lock-safe replacement & automatic cleanup\n• Hardened Android APK installer with full FileProvider roots & instant cached APK install retry",
            publishedAt = "2026-12-14",
            htmlUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/tag/v1.7.2",
            apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/v1.7.2/NextPad.apk",
            apkSizeBytes = 0L
        ),
        ReleaseHistoryItem(
            tagName = "v1.7.1",
            version = "1.7.1",
            title = "NEXTPAD v1.7.1 — Reliable Android Background Close & Exit Fix",
            releaseNotes = "• Fixed Android background service closing: swiping NEXTPAD away from Recent Apps now cleanly disconnects, stops the Foreground Service, and removes the notification\n• Upgraded notification 'Disconnect & Close' action to BroadcastReceiver (fixes Android 12–15 silent service block)\n• Added 1-tap 'Disconnect & Exit NEXTPAD' button in Settings and smooth Back-to-background minimization while connected",
            publishedAt = "2026-12-14",
            htmlUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/tag/v1.7.1",
            apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/v1.7.1/NextPad.apk",
            apkSizeBytes = 0L
        ),
        ReleaseHistoryItem(
            tagName = "v1.7.0",
            version = "1.7.0",
            title = "NEXTPAD v1.7.0 — Auto MTT Virtual Display Lifecycle & Smart Auto-Rotation",
            releaseNotes = "• Windows Host automatically opens Virtual Display Driver by MTT on start & closes it when exiting\n• Android smart connected auto-rotation (Auto Landscape + Free 360° Sensor), 1-tap Rotate button, keep-screen-awake & aspect-accurate touch mapping\n• Official glass & stylus app icon, About & Developers section, and Apple Glass UI Customizer",
            publishedAt = "2026-12-14",
            htmlUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/tag/v1.7.0",
            apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/v1.7.0/NextPad.apk",
            apkSizeBytes = 0L
        ),
        ReleaseHistoryItem(
            tagName = "v1.6.3",
            version = "1.6.3",
            title = "NEXTPAD v1.6.3 — Smart Auto-Rotation & Connected Landscape Mode",
            releaseNotes = "• Android app now automatically rotates to Landscape when viewing a connected Windows display (and supports Free 360° Sensor rotation across connected tabs even when system auto-rotate is off)\n• Added 1-tap Rotate button in Display & Full Display toolbars, Screen Rotation selector in Settings, keep-screen-awake while connected, and aspect-ratio-accurate touch/stylus coordinate mapping",
            publishedAt = "2026-12-14",
            htmlUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/tag/v1.6.3",
            apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/v1.6.3/NextPad.apk",
            apkSizeBytes = 0L
        ),
        ReleaseHistoryItem(
            tagName = "v1.6.2",
            version = "1.6.2",
            title = "NEXTPAD v1.6.2 — Official App Icon & Brand Identity",
            releaseNotes = "• Official NEXTPAD glass-panel & stylus launcher icon (Android Adaptive Icon + legacy mipmaps) and in-app logo\n• Matching Windows EXE, taskbar, system tray & website icon/logo identity",
            publishedAt = "2026-12-14",
            htmlUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/tag/v1.6.2",
            apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/v1.6.2/NextPad.apk",
            apkSizeBytes = 0L
        ),
        ReleaseHistoryItem(
            tagName = "v1.6.1",
            version = "1.6.1",
            title = "NEXTPAD v1.6.1 — In-App About & Developers Section",
            releaseNotes = "• Dedicated About & Developers showcase inside both Windows & Android apps\n• Features Abdalrahman Othman (embedded portrait) & Antigravity (vector logo), localized in EN/AR RTL with quick Website & GitHub links",
            publishedAt = "2026-12-14",
            htmlUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/tag/v1.6.1",
            apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/v1.6.1/NextPad.apk",
            apkSizeBytes = 0L
        ),
        ReleaseHistoryItem(
            tagName = "v1.6.0",
            version = "1.6.0",
            title = "NEXTPAD v1.6.0 — Apple Glass UI & Customize Your UI Studio",
            releaseNotes = "• Premium UI redesign across Windows & Android with floating glass navigation and bespoke controls\n• Customize Your UI Studio: Apple Glass / Classic / Elevated, 6 Accent Colors, Corner Roundness & Layout Density",
            publishedAt = "2026-12-14",
            htmlUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/tag/v1.6.0",
            apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/v1.6.0/NextPad.apk",
            apkSizeBytes = 0L
        ),
        ReleaseHistoryItem(
            tagName = "v1.5.0",
            version = "1.5.0",
            title = "NEXTPAD v1.5.0 — True Second Monitor + All Features",
            releaseNotes = "• 1-tap Second Monitor (Extended Desktop) toggle + live monitor switcher + Send Window to 2nd Screen\n• Touch, Stylus/Ink, Pro Annotate Overlay, Floating Control Deck & Keyboard all work directly on the Second Monitor",
            publishedAt = "2026-12-14",
            htmlUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/tag/v1.5.0",
            apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/v1.5.0/NextPad.apk",
            apkSizeBytes = 0L
        ),
        ReleaseHistoryItem(
            tagName = "v1.4.0",
            version = "1.4.0",
            title = "NEXTPAD v1.4.0 — Persistent Background Mode",
            releaseNotes = "• Windows System Tray background mode + single-instance wake-up + Start with Windows\n• Android Foreground Service keeps USB/Wi-Fi session alive in background with live notification & Disconnect control",
            publishedAt = "2026-12-14",
            htmlUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/tag/v1.4.0",
            apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/v1.4.0/NextPad.apk",
            apkSizeBytes = 0L
        ),
        ReleaseHistoryItem(
            tagName = "v1.3.0",
            version = "1.3.0",
            title = "NEXTPAD v1.3.0 — Full Display Mode & Pro Annotate Studio",
            releaseNotes = "• Immersive Full Display mode on Android + F11 Full Display on Windows\n• Pro Annotate Studio (Pen, Highlighter, Line, Arrow, Rectangle, Ellipse, Laser, Eraser, 8 colors, Undo/Redo, Save Annotated PNG)",
            publishedAt = "2026-12-14",
            htmlUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/tag/v1.3.0",
            apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/v1.3.0/NextPad.apk",
            apkSizeBytes = 0L
        ),
        ReleaseHistoryItem(
            tagName = "v1.2.0",
            version = "1.2.0",
            title = "NEXTPAD v1.2.0 — Automatic IddCx Virtual Display Driver",
            releaseNotes = "• Automatically checks & installs SignPath-signed Windows IddCx Virtual Display Driver on startup",
            publishedAt = "2026-12-14",
            htmlUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/tag/v1.2.0",
            apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/v1.2.0/NextPad.apk",
            apkSizeBytes = 0L
        ),
        ReleaseHistoryItem(
            tagName = "v1.1.0",
            version = "1.1.0",
            title = "NEXTPAD v1.1.0 — In-App GitHub Updater & Update History",
            releaseNotes = "• In-app GitHub release update checker & direct APK/EXE installer\n• Offline-cached Update History viewer\n• Verified package validation before install",
            publishedAt = "2026-12-14",
            htmlUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/tag/v1.1.0",
            apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/v1.1.0/NextPad.apk",
            apkSizeBytes = 0L
        ),
        ReleaseHistoryItem(
            tagName = "v1.0.0",
            version = "1.0.0",
            title = "NEXTPAD v1.0.0 — Initial Release",
            releaseNotes = "• USB-first (ADB) & local Wi-Fi, 100% offline\n• Mirroring, stylus pressure/tilt/palm rejection, Whiteboard PNG/PDF export, Touchpad, Control Deck, Arabic RTL & Dark/Light themes",
            publishedAt = "2026-12-13",
            htmlUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/tag/v1.0.0",
            apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/v1.0.0/NextPad.apk",
            apkSizeBytes = 0L
        )
    )
}

class AppUpdater(private val context: Context) {
    private val prefs = context.getSharedPreferences("nextpad_updates", Context.MODE_PRIVATE)

    fun loadCachedHistory(): List<ReleaseHistoryItem> {
        val raw = prefs.getString("cached_releases_json", null)
        if (!raw.isNullOrBlank()) {
            val parsed = runCatching { UpdateLogic.parseGitHubReleasesJson(raw) }.getOrNull()
            if (!parsed.isNullOrEmpty()) return parsed
        }
        return UpdateLogic.defaultOfflineHistory()
    }

    suspend fun checkForUpdates(): UpdateCheckOutcome = withContext(Dispatchers.IO) {
        val current = ProtocolConstants.APP_VERSION
        runCatching {
            val conn = (URL(UpdateLogic.RELEASES_API_URL).openConnection() as HttpURLConnection).apply {
                requestMethod = "GET"
                connectTimeout = 10000
                readTimeout = 12000
                setRequestProperty("Accept", "application/vnd.github+json")
                setRequestProperty("User-Agent", "NextPad-Android/$current")
            }
            val code = conn.responseCode
            if (code !in 200..299) {
                conn.disconnect()
                val cached = loadCachedHistory()
                return@withContext UpdateCheckOutcome(
                    succeeded = false,
                    updateAvailable = false,
                    currentVersion = current,
                    latestRelease = cached.firstOrNull(),
                    history = cached,
                    statusMessage = "GitHub returned HTTP $code (showing cached history)."
                )
            }
            val json = conn.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }
            conn.disconnect()

            val releases = UpdateLogic.parseGitHubReleasesJson(json)
            if (releases.isEmpty()) {
                val cached = loadCachedHistory()
                return@withContext UpdateCheckOutcome(true, false, current, cached.firstOrNull(), cached, "Up to date.")
            }

            prefs.edit().putString("cached_releases_json", json).apply()
            val latest = releases.first()
            val newer = UpdateLogic.isNewerVersion(latest.version, current) &&
                UpdateLogic.isTrustedDownloadUrl(latest.apkUrl)

            val msg = if (newer) {
                "Update available: ${latest.tagName} (installed: v$current)"
            } else {
                "NEXTPAD v$current is up to date."
            }
            UpdateCheckOutcome(true, newer, current, latest, releases, msg)
        }.getOrElse {
            val cached = loadCachedHistory()
            UpdateCheckOutcome(
                succeeded = false,
                updateAvailable = false,
                currentVersion = current,
                latestRelease = cached.firstOrNull(),
                history = cached,
                statusMessage = "Offline mode: showing cached update history."
            )
        }
    }

    suspend fun downloadApk(
        release: ReleaseHistoryItem,
        onProgress: (Float) -> Unit
    ): File = withContext(Dispatchers.IO) {
        val apkUrl = release.apkUrl
        if (!UpdateLogic.isTrustedDownloadUrl(apkUrl)) {
            throw IOException("Untrusted or missing APK download URL.")
        }

        val baseDir = context.getExternalFilesDir(Environment.DIRECTORY_DOWNLOADS) ?: context.filesDir
        val updatesDir = File(baseDir, "updates").apply { mkdirs() }
        val targetFile = File(updatesDir, "NextPad-${release.version}.apk")
        val tempFile = File(updatesDir, "NextPad-${release.version}.apk.part")

        // Reuse already-downloaded valid APK if user was sent to grant "Install unknown apps" permission
        if (targetFile.exists() && targetFile.length() > 1_000_000L) {
            val cachedMagic = ByteArray(2)
            val validCached = runCatching {
                FileInputStream(targetFile).use { it.read(cachedMagic) == 2 && cachedMagic[0] == 0x50.toByte() && cachedMagic[1] == 0x4B.toByte() }
            }.getOrDefault(false)
            if (validCached) {
                onProgress(1f)
                return@withContext targetFile
            }
        }

        var currentUrl = apkUrl!!
        var redirects = 0
        var conn: HttpURLConnection
        while (true) {
            conn = (URL(currentUrl).openConnection() as HttpURLConnection).apply {
                instanceFollowRedirects = false
                connectTimeout = 15000
                readTimeout = 30000
                setRequestProperty("User-Agent", "NextPad-Android/${ProtocolConstants.APP_VERSION}")
            }
            val code = conn.responseCode
            if (code in 301..308) {
                val loc = conn.getHeaderField("Location")
                conn.disconnect()
                if (loc.isNullOrBlank() || !UpdateLogic.isTrustedDownloadUrl(loc) || redirects++ > 5) {
                    throw IOException("Blocked untrusted redirect during update download.")
                }
                currentUrl = loc
            } else {
                break
            }
        }

        if (conn.responseCode !in 200..299) {
            val code = conn.responseCode
            conn.disconnect()
            throw IOException("Download failed with HTTP $code")
        }

        val total = conn.contentLengthLong.takeIf { it > 0 } ?: release.apkSizeBytes
        conn.inputStream.use { input ->
            FileOutputStream(tempFile).use { output ->
                val buf = ByteArray(32768)
                var received = 0L
                var read: Int
                while (input.read(buf).also { read = it } != -1) {
                    output.write(buf, 0, read)
                    received += read
                    if (total > 0) {
                        onProgress((received.toFloat() / total.toFloat()).coerceIn(0f, 1f))
                    }
                }
            }
        }
        conn.disconnect()

        // Verify APK / ZIP magic bytes ("PK")
        val magic = ByteArray(2)
        val ok = FileInputStream(tempFile).use { it.read(magic) == 2 && magic[0] == 0x50.toByte() && magic[1] == 0x4B.toByte() }
        if (!ok) {
            tempFile.delete()
            throw IOException("Downloaded file is not a valid Android APK.")
        }

        if (targetFile.exists()) targetFile.delete()
        if (!tempFile.renameTo(targetFile)) {
            tempFile.copyTo(targetFile, overwrite = true)
            tempFile.delete()
        }
        onProgress(1f)
        targetFile
    }

    fun launchApkInstaller(apkFile: File): Boolean {
        if (!context.packageManager.canRequestPackageInstalls()) {
            val permIntent = Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES).apply {
                data = Uri.parse("package:${context.packageName}")
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            }
            context.startActivity(permIntent)
            return false
        }

        val contentUri = FileProvider.getUriForFile(
            context,
            "${context.packageName}.fileprovider",
            apkFile
        )
        val installIntent = Intent(Intent.ACTION_VIEW).apply {
            setDataAndType(contentUri, "application/vnd.android.package-archive")
            addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        }
        context.startActivity(installIntent)
        return true
    }
}
