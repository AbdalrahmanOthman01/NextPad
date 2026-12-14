package com.nextpad.client.ui

import android.content.Context
import android.content.Intent
import android.content.pm.ActivityInfo
import android.net.Uri
import android.view.MotionEvent
import android.widget.Toast
import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutVertically
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Brush
import androidx.compose.material.icons.filled.Cable
import androidx.compose.material.icons.filled.DashboardCustomize
import androidx.compose.material.icons.filled.Fullscreen
import androidx.compose.material.icons.filled.FullscreenExit
import androidx.compose.material.icons.filled.Monitor
import androidx.compose.material.icons.filled.Settings
import androidx.compose.material.icons.filled.TouchApp
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Slider
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.ExperimentalComposeUiApi
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.input.pointer.pointerInteropFilter
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.nextpad.client.R
import com.nextpad.client.export.WhiteboardExporter
import com.nextpad.client.input.InputProcessor
import com.nextpad.client.model.ClientSettings
import com.nextpad.client.model.DeckButton
import com.nextpad.client.model.DrawTool
import com.nextpad.client.model.DrawingStroke
import com.nextpad.client.model.ScreenOrientationMode
import com.nextpad.client.model.SettingsRepository
import com.nextpad.client.model.StringsCatalog
import com.nextpad.client.model.StrokePoint
import com.nextpad.client.model.ThemeMode
import com.nextpad.client.model.TransportMode
import com.nextpad.client.model.UiAccent
import com.nextpad.client.model.UiCorner
import com.nextpad.client.model.UiDensity
import com.nextpad.client.model.UiStyle
import com.nextpad.client.protocol.PointerAction
import com.nextpad.client.protocol.PointerButton
import com.nextpad.client.protocol.PointerEventPacket
import com.nextpad.client.protocol.StylusAction
import com.nextpad.client.protocol.StylusEventPacket
import com.nextpad.client.protocol.StylusTool
import com.nextpad.client.protocol.ProtocolConstants
import com.nextpad.client.transport.ConnectionState
import com.nextpad.client.transport.NextPadClient
import com.nextpad.client.transport.NextPadConnectionService
import com.nextpad.client.transport.NextPadSessionHolder
import com.nextpad.client.ui.theme.LocalUiStyleConfig
import com.nextpad.client.ui.theme.NextPadBackdrop
import com.nextpad.client.ui.theme.NextPadSurfaceCard
import com.nextpad.client.ui.theme.NextPadTheme
import com.nextpad.client.update.AppUpdater
import com.nextpad.client.update.ReleaseHistoryItem
import com.nextpad.client.update.UpdateLogic
import kotlinx.coroutines.launch
import kotlin.math.atan2
import kotlin.math.cos
import kotlin.math.sin

private enum class NavTab { CONNECT, DISPLAY, DRAWING, TOUCHPAD, CONTROLS, SETTINGS }

@Composable
fun NextPadApp(
    context: Context,
    onImmersiveModeChanged: (Boolean) -> Unit = {},
    onOrientationChanged: (Int) -> Unit = {},
    onKeepScreenOnChanged: (Boolean) -> Unit = {},
    onMoveToBackground: () -> Unit = {},
    onExitApp: () -> Unit = {}
) {
    val repo = remember { SettingsRepository(context) }
    val updater = remember { AppUpdater(context) }
    val appScope = rememberCoroutineScope()
    var settings by remember { mutableStateOf(repo.loadSettings()) }
    var deckButtons by remember { mutableStateOf(repo.loadDeckButtons()) }
    var selectedTab by remember { mutableStateOf(NavTab.CONNECT) }
    var showOnboarding by remember { mutableStateOf(!settings.onboardingCompleted) }
    var isFullDisplay by remember { mutableStateOf(false) }

    LaunchedEffect(selectedTab, isFullDisplay) {
        val immersive = isFullDisplay && selectedTab == NavTab.DISPLAY
        onImmersiveModeChanged(immersive)
    }

    var updateHistory by remember { mutableStateOf(updater.loadCachedHistory()) }
    var availableUpdate by remember { mutableStateOf<ReleaseHistoryItem?>(null) }
    var showUpdatePrompt by remember { mutableStateOf(false) }
    var updateStatusText by remember { mutableStateOf("Installed: v${ProtocolConstants.APP_VERSION}") }
    var checkingUpdates by remember { mutableStateOf(false) }
    var downloadingUpdate by remember { mutableStateOf(false) }
    var downloadProgress by remember { mutableFloatStateOf(0f) }

    fun triggerUpdateCheck(showPopupIfFound: Boolean) {
        if (checkingUpdates) return
        appScope.launch {
            checkingUpdates = true
            updateStatusText = "Checking GitHub Releases..."
            val outcome = updater.checkForUpdates()
            updateHistory = outcome.history
            updateStatusText = outcome.statusMessage
            if (outcome.updateAvailable && outcome.latestRelease != null) {
                availableUpdate = outcome.latestRelease
                if (showPopupIfFound) showUpdatePrompt = true
            } else {
                availableUpdate = null
            }
            checkingUpdates = false
        }
    }

    fun acceptAndInstallUpdate(release: ReleaseHistoryItem) {
        if (downloadingUpdate) return
        appScope.launch {
            downloadingUpdate = true
            downloadProgress = 0f
            updateStatusText = "Downloading ${release.tagName} from GitHub..."
            runCatching {
                val apkFile = updater.downloadApk(release) { pct -> downloadProgress = pct }
                val launched = updater.launchApkInstaller(apkFile)
                updateStatusText = if (launched) {
                    "Installer opened for ${release.tagName}. Tap Install to finish."
                } else {
                    "Enable 'Allow from this source' for NEXTPAD, then tap Accept & Install again."
                }
            }.onFailure { err ->
                updateStatusText = "Update failed: ${err.message}"
                Toast.makeText(context, "Update failed: ${err.message}", Toast.LENGTH_LONG).show()
            }
            downloadingUpdate = false
        }
    }

    LaunchedEffect(Unit) {
        if (settings.autoCheckUpdates) {
            triggerUpdateCheck(showPopupIfFound = true)
        }
    }

    val client = remember {
        NextPadSessionHolder.getOrCreate(context) { token ->
            settings = settings.copy(savedToken = token)
            repo.saveSettings(settings)
        }
    }

    DisposableEffect(settings.runInBackground) {
        onDispose {
            // Keep connection alive in Foreground Service when background mode is enabled;
            // only disconnect on Activity close if the user explicitly turned background mode off.
            if (!settings.runInBackground) {
                client.disconnect()
                NextPadConnectionService.stop(context)
            }
        }
    }

    val connState by client.state.collectAsState()
    val telemetry by client.telemetry.collectAsState()

    // Pressing Back while connected with Background Mode enabled moves NEXTPAD smoothly to the background
    // instead of destroying the Activity. Swiping from Recents, tapping "Disconnect & Close" in the
    // notification, or tapping "Disconnect & Exit NEXTPAD" closes the app and service completely.
    BackHandler(enabled = settings.runInBackground && connState != ConnectionState.DISCONNECTED) {
        if (isFullDisplay) {
            isFullDisplay = false
        } else {
            onMoveToBackground()
        }
    }

    // Smart connected-screen rotation + keep-awake:
    // Automatically rotates to Sensor Landscape on connected Display (left/right USB) and unlocks
    // full 360° sensor rotation across connected tabs even when Android's system auto-rotate is off.
    LaunchedEffect(connState, selectedTab, isFullDisplay, settings.orientationMode) {
        val isConnected = connState == ConnectionState.CONNECTED
        onKeepScreenOnChanged(isConnected)
        val requested = when (settings.orientationMode) {
            ScreenOrientationMode.AUTO_LANDSCAPE -> when {
                isConnected && (selectedTab == NavTab.DISPLAY || isFullDisplay) ->
                    ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE
                isConnected ->
                    ActivityInfo.SCREEN_ORIENTATION_FULL_SENSOR
                else ->
                    ActivityInfo.SCREEN_ORIENTATION_UNSPECIFIED
            }
            ScreenOrientationMode.FREE_ROTATE ->
                ActivityInfo.SCREEN_ORIENTATION_FULL_SENSOR
            ScreenOrientationMode.LANDSCAPE ->
                ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE
            ScreenOrientationMode.PORTRAIT ->
                ActivityInfo.SCREEN_ORIENTATION_SENSOR_PORTRAIT
        }
        onOrientationChanged(requested)
    }
    val latestFrame by client.latestFrame.collectAsState()
    val discoveredHosts by client.discoveredHosts.collectAsState()
    val monitors by client.monitors.collectAsState()
    val activeMonitorIndex by client.activeMonitorIndex.collectAsState()
    val displayMode by client.displayMode.collectAsState()

    val lang = settings.languageCode
    val isRtl = StringsCatalog.isRtl(lang)
    fun tr(key: String) = StringsCatalog.t(lang, key)

    fun updateSettings(newSettings: ClientSettings) {
        settings = newSettings
        repo.saveSettings(newSettings)
    }

    NextPadTheme(
        themeMode = settings.themeMode,
        uiStyle = settings.uiStyle,
        uiAccent = settings.uiAccent,
        uiCorner = settings.uiCorner,
        uiDensity = settings.uiDensity,
        isRtl = isRtl
    ) {
        val hideChrome = isFullDisplay && selectedTab == NavTab.DISPLAY
        val uiCfg = LocalUiStyleConfig.current
        NextPadBackdrop {
            Scaffold(
                containerColor = Color.Transparent,
                bottomBar = {
                    if (!hideChrome) {
                        val navModifier = if (uiCfg.style == UiStyle.APPLE_GLASS) {
                            Modifier
                                .padding(horizontal = 12.dp, vertical = 10.dp)
                                .clip(RoundedCornerShape(26.dp))
                                .border(
                                    width = 1.dp,
                                    color = if (uiCfg.isDark) Color.White.copy(alpha = 0.28f) else Color.White.copy(alpha = 0.9f),
                                    shape = RoundedCornerShape(26.dp)
                                )
                        } else {
                            Modifier
                        }
                        NavigationBar(
                            modifier = navModifier,
                            containerColor = MaterialTheme.colorScheme.surface
                        ) {
                    NavigationBarItem(
                        selected = selectedTab == NavTab.CONNECT,
                        onClick = { selectedTab = NavTab.CONNECT },
                        icon = { Icon(Icons.Default.Cable, contentDescription = tr("nav_connect")) },
                        label = { Text(tr("nav_connect"), maxLines = 1, fontSize = 10.sp) }
                    )
                    NavigationBarItem(
                        selected = selectedTab == NavTab.DISPLAY,
                        onClick = { selectedTab = NavTab.DISPLAY },
                        icon = { Icon(Icons.Default.Monitor, contentDescription = tr("nav_display")) },
                        label = { Text(tr("nav_display"), maxLines = 1, fontSize = 10.sp) }
                    )
                    NavigationBarItem(
                        selected = selectedTab == NavTab.DRAWING,
                        onClick = { selectedTab = NavTab.DRAWING },
                        icon = { Icon(Icons.Default.Brush, contentDescription = tr("nav_drawing")) },
                        label = { Text(tr("nav_drawing"), maxLines = 1, fontSize = 10.sp) }
                    )
                    NavigationBarItem(
                        selected = selectedTab == NavTab.TOUCHPAD,
                        onClick = { selectedTab = NavTab.TOUCHPAD },
                        icon = { Icon(Icons.Default.TouchApp, contentDescription = tr("nav_touchpad")) },
                        label = { Text(tr("nav_touchpad"), maxLines = 1, fontSize = 10.sp) }
                    )
                    NavigationBarItem(
                        selected = selectedTab == NavTab.CONTROLS,
                        onClick = { selectedTab = NavTab.CONTROLS },
                        icon = { Icon(Icons.Default.DashboardCustomize, contentDescription = tr("nav_controls")) },
                        label = { Text(tr("nav_controls"), maxLines = 1, fontSize = 10.sp) }
                    )
                    NavigationBarItem(
                        selected = selectedTab == NavTab.SETTINGS,
                        onClick = { selectedTab = NavTab.SETTINGS },
                        icon = { Icon(Icons.Default.Settings, contentDescription = tr("nav_settings")) },
                        label = { Text(tr("nav_settings"), maxLines = 1, fontSize = 10.sp) }
                    )
                    }
                }
            }
        ) { innerPadding ->
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .padding(if (hideChrome) PaddingValues(0.dp) else innerPadding)
            ) {
                when (selectedTab) {
                    NavTab.CONNECT -> ConnectScreen(
                        settings = settings,
                        connState = connState,
                        telemetry = telemetry,
                        discoveredHosts = discoveredHosts,
                        tr = ::tr,
                        onSettingsChange = ::updateSettings,
                        onConnectUsb = {
                            if (settings.runInBackground) NextPadConnectionService.start(context)
                            client.connectUsb(settings)
                        },
                        onConnectWifi = { ip ->
                            val updated = settings.copy(lastHostIp = ip)
                            updateSettings(updated)
                            if (updated.runInBackground) NextPadConnectionService.start(context)
                            client.connectWifi(ip, updated)
                        },
                        onDisconnect = {
                            client.disconnect()
                            NextPadConnectionService.stop(context)
                        },
                        onOpenSecondMonitor = {
                            client.enableSecondMonitor(settings)
                            selectedTab = NavTab.DISPLAY
                        },
                        onScanLan = { client.discoverLanHosts() }
                    )

                    NavTab.DISPLAY -> DisplayScreen(
                        context = context,
                        settings = settings,
                        connState = connState,
                        latestFrame = latestFrame,
                        telemetry = telemetry,
                        client = client,
                        monitors = monitors,
                        activeMonitorIndex = activeMonitorIndex,
                        displayMode = displayMode,
                        deckButtons = deckButtons,
                        isFullDisplay = isFullDisplay,
                        onToggleFullDisplay = { isFullDisplay = !isFullDisplay },
                        onCycleOrientation = {
                            val order = ScreenOrientationMode.entries
                            val next = order[(order.indexOf(settings.orientationMode) + 1) % order.size]
                            updateSettings(settings.copy(orientationMode = next))
                            val labelKey = when (next) {
                                ScreenOrientationMode.AUTO_LANDSCAPE -> "orient_auto_land"
                                ScreenOrientationMode.FREE_ROTATE -> "orient_free"
                                ScreenOrientationMode.LANDSCAPE -> "orient_landscape"
                                ScreenOrientationMode.PORTRAIT -> "orient_portrait"
                            }
                            Toast.makeText(context, "🔄 ${tr(labelKey)}", Toast.LENGTH_SHORT).show()
                        },
                        onGoToConnect = {
                            isFullDisplay = false
                            selectedTab = NavTab.CONNECT
                        },
                        tr = ::tr
                    )

                    NavTab.DRAWING -> WhiteboardScreen(
                        context = context,
                        client = client,
                        tr = ::tr
                    )

                    NavTab.TOUCHPAD -> TouchpadScreen(
                        settings = settings,
                        client = client,
                        tr = ::tr
                    )

                    NavTab.CONTROLS -> ControlDeckScreen(
                        buttons = deckButtons,
                        onTrigger = { client.sendShortcut(it.shortcut) },
                        onUpdateButtons = {
                            deckButtons = it
                            repo.saveDeckButtons(it)
                        },
                        tr = ::tr
                    )

                    NavTab.SETTINGS -> SettingsScreen(
                        settings = settings,
                        telemetry = telemetry,
                        updateHistory = updateHistory,
                        availableUpdate = availableUpdate,
                        updateStatusText = updateStatusText,
                        checkingUpdates = checkingUpdates,
                        downloadingUpdate = downloadingUpdate,
                        downloadProgress = downloadProgress,
                        onSettingsChange = {
                            updateSettings(it)
                            if (!it.runInBackground) {
                                NextPadConnectionService.stop(context)
                            } else if (connState != ConnectionState.DISCONNECTED) {
                                NextPadConnectionService.start(context)
                            }
                            if (connState == ConnectionState.CONNECTED) {
                                client.sendDisplayConfig(it)
                            }
                        },
                        onCheckUpdates = { triggerUpdateCheck(showPopupIfFound = true) },
                        onAcceptUpdate = { rel -> acceptAndInstallUpdate(rel) },
                        onLaunchOnboarding = { showOnboarding = true },
                        onExitApp = onExitApp,
                        onOpenUrl = { url ->
                            runCatching {
                                context.startActivity(
                                    Intent(Intent.ACTION_VIEW, Uri.parse(url)).apply {
                                        addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                                    }
                                )
                            }
                        },
                        tr = ::tr
                    )
                }
            }
        }

        if (connState == ConnectionState.PAIRING_REQUIRED) {
            var pinInput by remember { mutableStateOf("") }
            AlertDialog(
                onDismissRequest = { client.disconnect() },
                title = { Text(tr("pairing_title")) },
                text = {
                    Column {
                        Text(tr("pairing_desc"))
                        if (telemetry.lastError.isNotBlank()) {
                            Spacer(Modifier.height(6.dp))
                            Text(telemetry.lastError, color = MaterialTheme.colorScheme.error, fontSize = 12.sp)
                        }
                        Spacer(Modifier.height(12.dp))
                        OutlinedTextField(
                            value = pinInput,
                            onValueChange = { if (it.length <= 6) pinInput = it.filter(Char::isDigit) },
                            label = { Text("6-Digit PIN") },
                            singleLine = true
                        )
                    }
                },
                confirmButton = {
                    Button(
                        enabled = pinInput.length == 6,
                        onClick = { client.submitPairingPin(pinInput) }
                    ) { Text(tr("confirm")) }
                },
                dismissButton = {
                    TextButton(onClick = { client.disconnect() }) { Text(tr("cancel")) }
                }
            )
        }

        if (showUpdatePrompt && availableUpdate != null) {
            val rel = availableUpdate!!
            AlertDialog(
                onDismissRequest = { if (!downloadingUpdate) showUpdatePrompt = false },
                title = { Text("${tr("update_available")}: ${rel.tagName}", fontWeight = FontWeight.Bold) },
                text = {
                    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        Text(rel.title, fontWeight = FontWeight.SemiBold)
                        Text(rel.releaseNotes, fontSize = 13.sp)
                        if (downloadingUpdate) {
                            LinearProgressIndicator(
                                progress = { downloadProgress },
                                modifier = Modifier.fillMaxWidth()
                            )
                            Text("${(downloadProgress * 100).toInt()}%", fontSize = 12.sp)
                        }
                    }
                },
                confirmButton = {
                    Button(
                        enabled = !downloadingUpdate,
                        onClick = { acceptAndInstallUpdate(rel) }
                    ) { Text(tr("accept_update")) }
                },
                dismissButton = {
                    TextButton(
                        enabled = !downloadingUpdate,
                        onClick = { showUpdatePrompt = false }
                    ) { Text(tr("cancel")) }
                }
            )
        }

        if (showOnboarding) {
            AlertDialog(
                onDismissRequest = {
                    showOnboarding = false
                    updateSettings(settings.copy(onboardingCompleted = true))
                },
                title = {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(10.dp)
                    ) {
                        Image(
                            painter = painterResource(id = R.drawable.nextpad_logo),
                            contentDescription = "NEXTPAD Logo",
                            modifier = Modifier.size(34.dp).clip(RoundedCornerShape(9.dp))
                        )
                        Text(tr("onboarding_title"), fontWeight = FontWeight.Bold)
                    }
                },
                text = { Text(tr("onboarding_body")) },
                confirmButton = {
                    Button(onClick = {
                        showOnboarding = false
                        updateSettings(settings.copy(onboardingCompleted = true))
                    }) { Text(tr("get_started")) }
                },
                dismissButton = {
                    TextButton(onClick = {
                        showOnboarding = false
                        updateSettings(settings.copy(onboardingCompleted = true))
                    }) { Text(tr("skip")) }
                }
            )
        }
        }
    }
}

@Composable
private fun ConnectScreen(
    settings: ClientSettings,
    connState: ConnectionState,
    telemetry: com.nextpad.client.transport.ClientTelemetry,
    discoveredHosts: List<com.nextpad.client.model.DiscoveredHost>,
    tr: (String) -> String,
    onSettingsChange: (ClientSettings) -> Unit,
    onConnectUsb: () -> Unit,
    onConnectWifi: (String) -> Unit,
    onDisconnect: () -> Unit,
    onOpenSecondMonitor: () -> Unit,
    onScanLan: suspend () -> List<com.nextpad.client.model.DiscoveredHost>
) {
    val scope = rememberCoroutineScope()
    var ipText by remember(settings.lastHostIp) { mutableStateOf(settings.lastHostIp) }
    var scanning by remember { mutableStateOf(false) }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            Image(
                painter = painterResource(id = R.drawable.nextpad_logo),
                contentDescription = "NEXTPAD Logo",
                modifier = Modifier.size(46.dp).clip(RoundedCornerShape(12.dp))
            )
            Column {
                Text("NEXTPAD", fontSize = 24.sp, fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.primary)
                Text(tr("offline_badge"), fontSize = 12.sp, color = MaterialTheme.colorScheme.secondary, fontWeight = FontWeight.SemiBold)
            }
        }

        // Status Card (Apple Glass / Studio Elevated / Classic)
        NextPadSurfaceCard {
            Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                val statusLabel = when (connState) {
                    ConnectionState.CONNECTED -> "${tr("status_connected")} — ${telemetry.hostName}"
                    ConnectionState.CONNECTING -> tr("status_connecting")
                    ConnectionState.PAIRING_REQUIRED -> tr("pairing_title")
                    ConnectionState.DISCONNECTED -> tr("status_disconnected")
                }
                Text(statusLabel, fontWeight = FontWeight.Bold, fontSize = 16.sp)
                if (telemetry.virtualDisplayStatus.isNotBlank()) {
                    Text(telemetry.virtualDisplayStatus, fontSize = 12.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
                }
                if (telemetry.lastError.isNotBlank() && connState != ConnectionState.CONNECTED) {
                    Text(telemetry.lastError, fontSize = 12.sp, color = MaterialTheme.colorScheme.error)
                }
                if (connState == ConnectionState.CONNECTED) {
                    Text(
                        "FPS: ${"%.1f".format(telemetry.fps)}  •  RTT: ${"%.1f".format(telemetry.transportRttMs)} ms  •  Decode: ${"%.1f".format(telemetry.decodeMs)} ms",
                        fontSize = 12.sp,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                    Button(onClick = onOpenSecondMonitor, modifier = Modifier.fillMaxWidth()) {
                        Text("🖥️ ${tr("open_second_monitor")}")
                    }
                    OutlinedButton(onClick = onDisconnect, modifier = Modifier.fillMaxWidth()) {
                        Text(tr("disconnect"))
                    }
                }
            }
        }

        // USB Primary Card
        NextPadSurfaceCard {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text("USB Primary Transport", fontWeight = FontWeight.SemiBold, fontSize = 16.sp)
                Text(
                    "Connect via USB cable with USB Debugging enabled. NEXTPAD Windows Host automatically tunnels 127.0.0.1:${settings.port}.",
                    fontSize = 12.sp,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
                Button(
                    onClick = onConnectUsb,
                    enabled = settings.transportMode != TransportMode.WIFI_ONLY,
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Text(tr("usb_connect"))
                }
            }
        }

        // Local Wi-Fi Card
        if (settings.transportMode != TransportMode.USB_ONLY) {
            NextPadSurfaceCard {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text("Optional Local Wi-Fi (Offline LAN)", fontWeight = FontWeight.SemiBold, fontSize = 16.sp)
                    OutlinedTextField(
                        value = ipText,
                        onValueChange = { ipText = it },
                        label = { Text("Windows Host Local IP") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                        Button(onClick = { onConnectWifi(ipText) }, modifier = Modifier.weight(1f)) {
                            Text(tr("wifi_connect"))
                        }
                        FilledTonalButton(
                            enabled = !scanning,
                            onClick = {
                                scope.launch {
                                    scanning = true
                                    onScanLan()
                                    scanning = false
                                }
                            }
                        ) { Text(if (scanning) "..." else tr("scan_lan")) }
                    }

                    discoveredHosts.forEach { host ->
                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(RoundedCornerShape(8.dp))
                                .background(MaterialTheme.colorScheme.surfaceVariant)
                                .clickable {
                                    ipText = host.ipAddress
                                    onConnectWifi(host.ipAddress)
                                }
                                .padding(10.dp),
                            horizontalArrangement = Arrangement.SpaceBetween
                        ) {
                            Text(host.hostName, fontWeight = FontWeight.Medium)
                            Text("${host.ipAddress}:${host.port}", fontSize = 12.sp)
                        }
                    }
                }
            }
        }
    }
}

@OptIn(ExperimentalComposeUiApi::class)
@Composable
private fun DisplayScreen(
    context: Context,
    settings: ClientSettings,
    connState: ConnectionState,
    latestFrame: android.graphics.Bitmap?,
    telemetry: com.nextpad.client.transport.ClientTelemetry,
    client: NextPadClient,
    monitors: List<com.nextpad.client.transport.RemoteMonitor>,
    activeMonitorIndex: Int,
    displayMode: String,
    deckButtons: List<DeckButton>,
    isFullDisplay: Boolean,
    onToggleFullDisplay: () -> Unit,
    onCycleOrientation: () -> Unit,
    onGoToConnect: () -> Unit,
    tr: (String) -> String
) {
    var boxSize by remember { mutableStateOf(IntSize(1, 1)) }
    var annotateMode by remember { mutableStateOf(false) }
    var showAnnotateDock by remember { mutableStateOf(false) }
    var pinAnnotateDock by remember { mutableStateOf(false) }
    var showQuickDeck by remember { mutableStateOf(false) }
    var isActivelyDrawing by remember { mutableStateOf(false) }
    var fillScreen by remember { mutableStateOf(true) }
    var frozen by remember { mutableStateOf(false) }
    var showKeyboardDialog by remember { mutableStateOf(false) }
    var stylusInRange by remember { mutableStateOf(false) }
    val isExtended = displayMode.equals("extended", ignoreCase = true)

    // Professional Annotation Studio state (same rich toolset as Whiteboard)
    var activeTool by remember { mutableStateOf(DrawTool.PEN) }
    var activeColor by remember { mutableStateOf(SettingsRepository.whiteboardPalette[0]) }
    var brushWidth by remember { mutableFloatStateOf(7f) }
    val annotationStrokes = remember { mutableStateListOf<DrawingStroke>() }
    val annotationRedo = remember { mutableStateListOf<DrawingStroke>() }
    var livePoints by remember { mutableStateOf<List<StrokePoint>>(emptyList()) }
    var lastSentX by remember { mutableFloatStateOf(-1f) }
    var lastSentY by remember { mutableFloatStateOf(-1f) }

    fun colorToHex(c: Color): String = "#%06X".format(0xFFFFFF and c.toArgb())

    fun toolBadge(tool: DrawTool): Pair<String, String> = when (tool) {
        DrawTool.PEN -> "✒️" to "Pen"
        DrawTool.HIGHLIGHTER -> "🖍️" to "Highlight"
        DrawTool.LINE -> "／" to "Line"
        DrawTool.ARROW -> "↗" to "Arrow"
        DrawTool.RECTANGLE -> "▭" to "Rect"
        DrawTool.ELLIPSE -> "◯" to "Circle"
        DrawTool.LASER -> "🔴" to "Laser"
        DrawTool.ERASER -> "⌫" to "Eraser"
    }

    fun eraseNear(nx: Float, ny: Float) {
        val threshold = 0.04f
        val idx = annotationStrokes.indexOfLast { stroke ->
            stroke.points.any { pt ->
                val dx = pt.x - nx
                val dy = pt.y - ny
                (dx * dx + dy * dy) <= threshold * threshold
            }
        }
        if (idx >= 0) {
            annotationRedo.add(annotationStrokes.removeAt(idx))
            client.sendControlCommand("annotation_erase_index", mapOf("index" to idx.toString()))
        }
    }

    Column(Modifier.fillMaxSize()) {
        // Top Toolbar (hidden automatically in Full Display mode for 100% edge-to-edge screen)
        if (!isFullDisplay) {
            LazyRow(
                modifier = Modifier
                    .fillMaxWidth()
                    .background(MaterialTheme.colorScheme.surface)
                    .padding(horizontal = 8.dp, vertical = 6.dp),
                horizontalArrangement = Arrangement.spacedBy(6.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                item {
                    Text(
                        "${"%.0f".format(telemetry.fps)} FPS • ${"%.0f".format(telemetry.transportRttMs)}ms",
                        fontSize = 12.sp,
                        fontWeight = FontWeight.SemiBold,
                        modifier = Modifier.padding(horizontal = 6.dp)
                    )
                }
                item {
                    FilterChip(
                        selected = isExtended,
                        onClick = {
                            if (isExtended) client.enableMirrorMode(settings)
                            else client.enableSecondMonitor(settings)
                        },
                        label = { Text(if (isExtended) "🖥️ ${tr("second_monitor")} ON" else "🖥️ ${tr("second_monitor")}") }
                    )
                }
                if (monitors.size > 1) {
                    items(monitors) { mon ->
                        FilterChip(
                            selected = activeMonitorIndex == mon.index,
                            onClick = {
                                val mode = if (mon.isPrimary) "mirror" else "extended"
                                client.sendDisplayConfig(settings, monitorIndex = mon.index, mode = mode)
                            },
                            label = { Text(if (mon.isVirtual) "Virtual #${mon.index + 1}" else "Screen ${mon.index + 1}", fontSize = 11.sp) }
                        )
                    }
                }
                if (isExtended) {
                    item {
                        FilledTonalButton(onClick = { client.moveActiveWindowToSecondMonitor() }) {
                            Text("⇄ ${tr("send_window")}")
                        }
                    }
                }
                item {
                    FilledTonalButton(onClick = onToggleFullDisplay) {
                        Icon(Icons.Default.Fullscreen, contentDescription = tr("full_display"), modifier = Modifier.size(18.dp))
                        Spacer(Modifier.width(4.dp))
                        Text(tr("full_display"))
                    }
                }
                item {
                    val rotLabel = when (settings.orientationMode) {
                        ScreenOrientationMode.AUTO_LANDSCAPE -> tr("orient_auto_land")
                        ScreenOrientationMode.FREE_ROTATE -> tr("orient_free")
                        ScreenOrientationMode.LANDSCAPE -> tr("orient_landscape")
                        ScreenOrientationMode.PORTRAIT -> tr("orient_portrait")
                    }
                    FilterChip(
                        selected = settings.orientationMode != ScreenOrientationMode.PORTRAIT,
                        onClick = onCycleOrientation,
                        label = { Text("🔄 $rotLabel", fontSize = 12.sp) }
                    )
                }
                item {
                    FilterChip(
                        selected = annotateMode,
                        onClick = {
                            annotateMode = !annotateMode
                            showAnnotateDock = annotateMode
                            if (annotateMode) showQuickDeck = false
                        },
                        label = { Text("✒️ ${tr("annotate")}") }
                    )
                }
                item {
                    FilterChip(
                        selected = showQuickDeck,
                        onClick = {
                            showQuickDeck = !showQuickDeck
                            if (showQuickDeck) showAnnotateDock = false
                        },
                        label = { Text("🎛️ ${tr("nav_controls")}") }
                    )
                }
                item {
                    FilterChip(
                        selected = !fillScreen,
                        onClick = { fillScreen = !fillScreen },
                        label = { Text(if (fillScreen) "Fill" else "Fit") }
                    )
                }
                item {
                    FilterChip(
                        selected = frozen,
                        onClick = {
                            frozen = !frozen
                            client.sendControlCommand("freeze", mapOf("enabled" to frozen.toString()))
                        },
                        label = { Text(tr("freeze")) }
                    )
                }
                item {
                    FilledTonalButton(onClick = { showKeyboardDialog = true }) {
                        Text(tr("send_text"))
                    }
                }
            }
        }

        // OUTER CONTAINER: NO pointerInteropFilter here so ALL floating buttons receive clicks 100% reliably!
        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(Color.Black)
        ) {
            // LAYER 1 (Bottom): Dedicated Interactive Stream & Drawing Touch Surface
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .onSizeChanged { boxSize = it }
                    .pointerInteropFilter { event ->
                        if (boxSize.width <= 0 || boxSize.height <= 0) {
                            return@pointerInteropFilter true
                        }

                        val (nx, ny) = InputProcessor.mapTouchToFrame(
                            x = event.x,
                            y = event.y,
                            boxWidth = boxSize.width.toFloat(),
                            boxHeight = boxSize.height.toFloat(),
                            frameWidth = latestFrame?.width?.toFloat() ?: 0f,
                            frameHeight = latestFrame?.height?.toFloat() ?: 0f,
                            fillScreen = fillScreen
                        )
                        val toolType = event.getToolType(0)
                        val isStylus = toolType == MotionEvent.TOOL_TYPE_STYLUS || toolType == MotionEvent.TOOL_TYPE_ERASER
                        val isFinger = toolType == MotionEvent.TOOL_TYPE_FINGER

                        if (isStylus) {
                            stylusInRange = event.actionMasked != MotionEvent.ACTION_UP &&
                                event.actionMasked != MotionEvent.ACTION_CANCEL &&
                                event.actionMasked != MotionEvent.ACTION_HOVER_EXIT
                        }

                        if (InputProcessor.shouldRejectPalm(settings.palmRejection, stylusInRange, isFinger)) {
                            return@pointerInteropFilter true
                        }

                        // Pro Annotate Studio (works offline on frozen/live frame AND syncs live to Windows Desktop Overlay)
                        if (annotateMode) {
                            val effectiveTool = if (toolType == MotionEvent.TOOL_TYPE_ERASER) DrawTool.ERASER else activeTool
                            val hex = colorToHex(activeColor)
                            val isFreehand = effectiveTool == DrawTool.PEN || effectiveTool == DrawTool.HIGHLIGHTER
                            val opacity = if (effectiveTool == DrawTool.HIGHLIGHTER) 0.42f else 1.0f
                            val sendSize = brushWidth * if (effectiveTool == DrawTool.HIGHLIGHTER) 2.6f else 1.0f

                            when (event.actionMasked) {
                                MotionEvent.ACTION_DOWN -> {
                                    isActivelyDrawing = true
                                    // Auto-hide dock while drawing so user gets 100% unobstructed canvas!
                                    if (!pinAnnotateDock && showAnnotateDock) {
                                        showAnnotateDock = false
                                    }
                                    annotationRedo.clear()
                                    livePoints = listOf(StrokePoint(nx, ny, event.pressure.coerceIn(0.2f, 1f)))
                                    lastSentX = nx
                                    lastSentY = ny
                                    when (effectiveTool) {
                                        DrawTool.LASER -> client.sendControlCommand("laser", mapOf("x" to nx.toString(), "y" to ny.toString()))
                                        DrawTool.ERASER -> eraseNear(nx, ny)
                                        DrawTool.PEN, DrawTool.HIGHLIGHTER -> client.sendControlCommand("annotation_begin")
                                        else -> Unit
                                    }
                                }
                                MotionEvent.ACTION_MOVE -> {
                                    when (effectiveTool) {
                                        DrawTool.LASER -> {
                                            livePoints = listOf(StrokePoint(nx, ny, 1f))
                                            client.sendControlCommand("laser", mapOf("x" to nx.toString(), "y" to ny.toString()))
                                        }
                                        DrawTool.ERASER -> eraseNear(nx, ny)
                                        DrawTool.PEN, DrawTool.HIGHLIGHTER -> {
                                            livePoints = livePoints + StrokePoint(nx, ny, event.pressure.coerceIn(0.2f, 1f))
                                            if (lastSentX >= 0f) {
                                                client.sendControlCommand(
                                                    "annotation_line",
                                                    mapOf(
                                                        "x1" to lastSentX.toString(),
                                                        "y1" to lastSentY.toString(),
                                                        "x2" to nx.toString(),
                                                        "y2" to ny.toString(),
                                                        "color" to hex,
                                                        "size" to sendSize.toString(),
                                                        "opacity" to opacity.toString()
                                                    )
                                                )
                                            }
                                            lastSentX = nx
                                            lastSentY = ny
                                        }
                                        else -> {
                                            val start = livePoints.firstOrNull() ?: StrokePoint(nx, ny, 1f)
                                            livePoints = listOf(start, StrokePoint(nx, ny, 1f))
                                        }
                                    }
                                }
                                MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
                                    isActivelyDrawing = false
                                    if (livePoints.isNotEmpty() && effectiveTool != DrawTool.LASER && effectiveTool != DrawTool.ERASER) {
                                        val stroke = DrawingStroke(
                                            tool = effectiveTool,
                                            colorArgb = activeColor.toArgb().toLong() and 0xFFFFFFFFL,
                                            strokeWidth = brushWidth,
                                            points = livePoints
                                        )
                                        annotationStrokes.add(stroke)
                                        if (isFreehand) {
                                            client.sendControlCommand("annotation_end")
                                        } else {
                                            val p1 = livePoints.first()
                                            val p2 = livePoints.last()
                                            val shapeName = when (effectiveTool) {
                                                DrawTool.LINE -> "line"
                                                DrawTool.ARROW -> "arrow"
                                                DrawTool.RECTANGLE -> "rectangle"
                                                DrawTool.ELLIPSE -> "ellipse"
                                                else -> "line"
                                            }
                                            client.sendControlCommand(
                                                "annotation_shape",
                                                mapOf(
                                                    "shape" to shapeName,
                                                    "x1" to p1.x.toString(),
                                                    "y1" to p1.y.toString(),
                                                    "x2" to p2.x.toString(),
                                                    "y2" to p2.y.toString(),
                                                    "color" to hex,
                                                    "size" to sendSize.toString(),
                                                    "opacity" to "1.0"
                                                )
                                            )
                                        }
                                    }
                                    livePoints = emptyList()
                                    lastSentX = -1f
                                    lastSentY = -1f
                                }
                            }
                            return@pointerInteropFilter true
                        }

                        if (connState != ConnectionState.CONNECTED) {
                            return@pointerInteropFilter true
                        }

                        if (isStylus) {
                            val action = when (event.actionMasked) {
                                MotionEvent.ACTION_HOVER_MOVE, MotionEvent.ACTION_HOVER_ENTER -> StylusAction.HOVER
                                MotionEvent.ACTION_DOWN -> StylusAction.DOWN
                                MotionEvent.ACTION_MOVE -> StylusAction.MOVE
                                MotionEvent.ACTION_UP -> StylusAction.UP
                                else -> StylusAction.CANCEL
                            }
                            val tiltRad = event.getAxisValue(MotionEvent.AXIS_TILT)
                            val orientRad = event.getAxisValue(MotionEvent.AXIS_ORIENTATION)
                            val (tiltX, tiltY) = InputProcessor.computeTiltDegrees(tiltRad, orientRad)
                            val pressure = InputProcessor.applyPressureCurve(event.pressure, settings.pressureGamma)
                            val stylusTool = if (toolType == MotionEvent.TOOL_TYPE_ERASER) StylusTool.ERASER else StylusTool.PEN
                            val buttons: Short = if ((event.buttonState and MotionEvent.BUTTON_STYLUS_PRIMARY) != 0) 1 else 0

                            client.sendStylus(
                                StylusEventPacket(
                                    action = action,
                                    toolType = stylusTool,
                                    buttons = buttons,
                                    normX = nx,
                                    normY = ny,
                                    pressure = pressure,
                                    tiltX = tiltX,
                                    tiltY = tiltY,
                                    orientation = Math.toDegrees(orientRad.toDouble()).toFloat(),
                                    contactId = event.getPointerId(0) + 1,
                                    capabilityFlags = 7
                                )
                            )
                        } else {
                            when (event.actionMasked) {
                                MotionEvent.ACTION_DOWN -> client.sendPointer(
                                    PointerEventPacket(PointerAction.BUTTON_DOWN, PointerButton.LEFT, nx, ny)
                                )
                                MotionEvent.ACTION_MOVE -> client.sendPointer(
                                    PointerEventPacket(PointerAction.ABSOLUTE_MOVE, PointerButton.NONE, nx, ny)
                                )
                                MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> client.sendPointer(
                                    PointerEventPacket(PointerAction.BUTTON_UP, PointerButton.LEFT, nx, ny)
                                )
                            }
                        }
                        true
                    },
                contentAlignment = Alignment.Center
            ) {
                if (latestFrame != null) {
                    Image(
                        bitmap = latestFrame.asImageBitmap(),
                        contentDescription = "Windows Display Stream",
                        modifier = Modifier.fillMaxSize(),
                        contentScale = if (fillScreen) ContentScale.FillBounds else ContentScale.Fit
                    )
                }

                // Live Pro Annotation Overlay Canvas (renders strokes + live shape previews over display)
                if (annotationStrokes.isNotEmpty() || livePoints.isNotEmpty()) {
                    Canvas(modifier = Modifier.fillMaxSize()) {
                        val all = annotationStrokes + if (livePoints.isNotEmpty()) {
                            listOf(
                                DrawingStroke(
                                    tool = activeTool,
                                    colorArgb = activeColor.toArgb().toLong() and 0xFFFFFFFFL,
                                    strokeWidth = brushWidth,
                                    points = livePoints
                                )
                            )
                        } else emptyList()

                        all.forEach { stroke ->
                            drawStrokeVector(stroke, opaqueEraser = false)
                        }
                    }
                }
            }

            // LAYER 2A: Guided Empty State (sits above input layer so button is clickable!)
            if (latestFrame == null && !annotateMode) {
                Card(
                    modifier = Modifier.align(Alignment.Center).padding(24.dp),
                    colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surface.copy(alpha = 0.92f))
                ) {
                    Column(
                        modifier = Modifier.padding(20.dp),
                        horizontalAlignment = Alignment.CenterHorizontally,
                        verticalArrangement = Arrangement.spacedBy(10.dp)
                    ) {
                        Text(
                            if (connState == ConnectionState.CONNECTED) "Waiting for Windows frame..."
                            else "Display Ready",
                            fontWeight = FontWeight.Bold,
                            fontSize = 17.sp
                        )
                        Text(
                            if (connState == ConnectionState.CONNECTED) "Your Windows monitor stream will appear here momentarily."
                            else "Connect to your Windows PC via USB or Wi-Fi to mirror or extend your desktop — or tap Annotate to sketch right now.",
                            fontSize = 13.sp,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                        if (connState != ConnectionState.CONNECTED) {
                            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                Button(onClick = onGoToConnect) { Text(tr("nav_connect")) }
                                OutlinedButton(onClick = {
                                    annotateMode = true
                                    showAnnotateDock = true
                                }) { Text("✒️ ${tr("annotate")}") }
                            }
                        }
                    }
                }
            }

            // LAYER 2B: Floating Full Display Mini Pill (top-end, fades away while actively drawing)
            androidx.compose.animation.AnimatedVisibility(
                visible = isFullDisplay && !isActivelyDrawing,
                enter = fadeIn(),
                exit = fadeOut(),
                modifier = Modifier.align(Alignment.TopEnd).padding(12.dp)
            ) {
                Surface(
                    color = Color(0xD80F172A),
                    shape = RoundedCornerShape(999.dp),
                    border = androidx.compose.foundation.BorderStroke(1.dp, Color(0x6694A3B8))
                ) {
                    Row(
                        modifier = Modifier.padding(horizontal = 8.dp, vertical = 4.dp),
                        horizontalArrangement = Arrangement.spacedBy(4.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Text(
                            "${"%.0f".format(telemetry.fps)} FPS",
                            color = Color(0xFF10B981),
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            modifier = Modifier.padding(horizontal = 6.dp)
                        )
                        TextButton(
                            onClick = {
                                if (isExtended) client.enableMirrorMode(settings)
                                else client.enableSecondMonitor(settings)
                            },
                            contentPadding = PaddingValues(horizontal = 6.dp, vertical = 2.dp)
                        ) {
                            Text(
                                if (isExtended) "🖥️ 2nd" else "Mirror",
                                color = if (isExtended) Color(0xFF34D399) else Color.White,
                                fontSize = 11.sp
                            )
                        }
                        if (isExtended) {
                            TextButton(
                                onClick = { client.moveActiveWindowToSecondMonitor() },
                                contentPadding = PaddingValues(horizontal = 6.dp, vertical = 2.dp)
                            ) {
                                Text("⇄", color = Color.White, fontSize = 13.sp)
                            }
                        }
                        TextButton(
                            onClick = {
                                annotateMode = !annotateMode
                                showAnnotateDock = annotateMode
                                if (annotateMode) showQuickDeck = false
                            },
                            contentPadding = PaddingValues(horizontal = 6.dp, vertical = 2.dp)
                        ) {
                            Text(
                                if (annotateMode) "✒️ ON" else "✒️",
                                color = if (annotateMode) Color(0xFF60A5FA) else Color.White,
                                fontSize = 12.sp
                            )
                        }
                        TextButton(
                            onClick = {
                                showQuickDeck = !showQuickDeck
                                if (showQuickDeck) showAnnotateDock = false
                            },
                            contentPadding = PaddingValues(horizontal = 6.dp, vertical = 2.dp)
                        ) {
                            Text(
                                "🎛️",
                                color = if (showQuickDeck) Color(0xFF60A5FA) else Color.White,
                                fontSize = 12.sp
                            )
                        }
                        TextButton(
                            onClick = { showKeyboardDialog = true },
                            contentPadding = PaddingValues(horizontal = 6.dp, vertical = 2.dp)
                        ) {
                            Text("⌨️", color = Color.White, fontSize = 12.sp)
                        }
                        TextButton(
                            onClick = onCycleOrientation,
                            contentPadding = PaddingValues(horizontal = 6.dp, vertical = 2.dp)
                        ) {
                            Text("🔄", color = Color.White, fontSize = 12.sp)
                        }
                        TextButton(
                            onClick = onToggleFullDisplay,
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 2.dp)
                        ) {
                            Icon(Icons.Default.FullscreenExit, contentDescription = tr("exit_full"), tint = Color.White, modifier = Modifier.size(16.dp))
                            Spacer(Modifier.width(3.dp))
                            Text(tr("exit_full"), color = Color.White, fontSize = 12.sp)
                        }
                    }
                }
            }

            // LAYER 2B-2: Floating Mini Control Deck Bar (usable right on top of 2nd Monitor / Full Display!)
            androidx.compose.animation.AnimatedVisibility(
                visible = showQuickDeck && !isActivelyDrawing,
                enter = slideInVertically(initialOffsetY = { it / 2 }) + fadeIn(),
                exit = slideOutVertically(targetOffsetY = { it / 2 }) + fadeOut(),
                modifier = Modifier.align(Alignment.BottomCenter).padding(10.dp).fillMaxWidth()
            ) {
                Surface(
                    modifier = Modifier.fillMaxWidth().pointerInput(Unit) {},
                    color = MaterialTheme.colorScheme.surface.copy(alpha = 0.95f),
                    shape = RoundedCornerShape(16.dp),
                    border = androidx.compose.foundation.BorderStroke(1.dp, MaterialTheme.colorScheme.outlineVariant),
                    shadowElevation = 10.dp
                ) {
                    Column(Modifier.padding(10.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                        Row(
                            Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Text("🎛️ ${tr("nav_controls")}", fontWeight = FontWeight.Bold, fontSize = 13.sp)
                            TextButton(
                                onClick = { showQuickDeck = false },
                                contentPadding = PaddingValues(horizontal = 8.dp, vertical = 0.dp)
                            ) { Text("Hide", fontSize = 12.sp) }
                        }
                        LazyRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            items(deckButtons, key = { it.id }) { btn ->
                                Button(
                                    onClick = { client.sendShortcut(btn.shortcut) },
                                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp)
                                ) {
                                    Text("${btn.icon} ${btn.label}", fontSize = 12.sp)
                                }
                            }
                        }
                    }
                }
            }

            // LAYER 2C: Compact Floating Quick Trigger Pill (appears cleanly when Annotate is ON & dock is hidden!)
            androidx.compose.animation.AnimatedVisibility(
                visible = annotateMode && !showAnnotateDock && !isActivelyDrawing,
                enter = fadeIn(),
                exit = fadeOut(),
                modifier = Modifier.align(Alignment.BottomEnd).padding(14.dp)
            ) {
                Surface(
                    color = Color(0xE00F172A),
                    shape = RoundedCornerShape(999.dp),
                    border = androidx.compose.foundation.BorderStroke(1.dp, Color(0x6694A3B8)),
                    shadowElevation = 8.dp
                ) {
                    Row(
                        modifier = Modifier.padding(horizontal = 8.dp, vertical = 6.dp),
                        horizontalArrangement = Arrangement.spacedBy(6.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        // Active Color + Tool Button -> Tap to expand Annotate Studio anytime
                        Row(
                            modifier = Modifier
                                .clip(RoundedCornerShape(999.dp))
                                .background(MaterialTheme.colorScheme.primary)
                                .clickable { showAnnotateDock = true }
                                .padding(horizontal = 12.dp, vertical = 7.dp),
                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Box(
                                modifier = Modifier
                                    .size(12.dp)
                                    .clip(CircleShape)
                                    .background(activeColor)
                                    .border(1.5.dp, Color.White, CircleShape)
                            )
                            Text(
                                "${toolBadge(activeTool).first} ${tr("tools")}",
                                color = Color.White,
                                fontSize = 12.sp,
                                fontWeight = FontWeight.SemiBold
                            )
                        }

                        if (annotationStrokes.isNotEmpty()) {
                            TextButton(
                                onClick = {
                                    if (annotationStrokes.isNotEmpty()) {
                                        annotationRedo.add(annotationStrokes.removeAt(annotationStrokes.lastIndex))
                                        client.sendControlCommand("annotation_undo")
                                    }
                                },
                                contentPadding = PaddingValues(horizontal = 8.dp, vertical = 4.dp)
                            ) {
                                Text("↩", color = Color.White, fontSize = 15.sp, fontWeight = FontWeight.Bold)
                            }
                        }

                        TextButton(
                            onClick = {
                                annotateMode = false
                                showAnnotateDock = false
                            },
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 4.dp)
                        ) {
                            Text("✕", color = Color(0xFFFCA5A5), fontSize = 14.sp, fontWeight = FontWeight.Bold)
                        }
                    }
                }
            }

            // LAYER 2D: Expandable Pro Annotation Studio Dock (auto-hides on draw unless pinned!)
            androidx.compose.animation.AnimatedVisibility(
                visible = annotateMode && showAnnotateDock,
                enter = slideInVertically(initialOffsetY = { it / 2 }) + fadeIn(),
                exit = slideOutVertically(targetOffsetY = { it / 2 }) + fadeOut(),
                modifier = Modifier
                    .align(Alignment.BottomCenter)
                    .padding(10.dp)
                    .fillMaxWidth()
            ) {
                Surface(
                    modifier = Modifier
                        .fillMaxWidth()
                        .pointerInput(Unit) { /* Consume stray touches on dock so they never draw behind it */ },
                    color = MaterialTheme.colorScheme.surface.copy(alpha = 0.96f),
                    shape = RoundedCornerShape(18.dp),
                    border = androidx.compose.foundation.BorderStroke(1.dp, MaterialTheme.colorScheme.outlineVariant),
                    shadowElevation = 12.dp
                ) {
                    Column(
                        modifier = Modifier.padding(12.dp),
                        verticalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        // Row 1: All 8 Professional Tools with icons & labels
                        LazyRow(
                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            items(DrawTool.entries) { tool ->
                                val (icon, name) = toolBadge(tool)
                                FilterChip(
                                    selected = activeTool == tool,
                                    onClick = { activeTool = tool },
                                    label = { Text("$icon $name", fontSize = 12.sp) }
                                )
                            }
                        }

                        // Row 2: 8 Color Swatches (32dp touch targets with active check)
                        LazyRow(
                            horizontalArrangement = Arrangement.spacedBy(10.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            items(SettingsRepository.whiteboardPalette) { col ->
                                val selected = activeColor == col
                                Box(
                                    modifier = Modifier
                                        .size(32.dp)
                                        .clip(CircleShape)
                                        .background(col)
                                        .border(
                                            if (selected) 3.dp else 1.dp,
                                            if (selected) MaterialTheme.colorScheme.primary else Color.Gray,
                                            CircleShape
                                        )
                                        .clickable { activeColor = col },
                                    contentAlignment = Alignment.Center
                                ) {
                                    if (selected) {
                                        Text(
                                            "✓",
                                            color = if (col == Color.White) Color.Black else Color.White,
                                            fontSize = 14.sp,
                                            fontWeight = FontWeight.Bold
                                        )
                                    }
                                }
                            }
                        }

                        // Row 3: Live Visual Brush Size Preview + Slider
                        Row(
                            Modifier.fillMaxWidth(),
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            Box(
                                modifier = Modifier
                                    .size(28.dp)
                                    .clip(CircleShape)
                                    .background(MaterialTheme.colorScheme.surfaceVariant),
                                contentAlignment = Alignment.Center
                            ) {
                                Box(
                                    modifier = Modifier
                                        .size((brushWidth * 0.65f).coerceIn(4f, 22f).dp)
                                        .clip(CircleShape)
                                        .background(activeColor)
                                )
                            }
                            Text("${brushWidth.toInt()}px", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                            Slider(
                                value = brushWidth,
                                onValueChange = { brushWidth = it },
                                valueRange = 2f..32f,
                                modifier = Modifier.weight(1f).height(30.dp)
                            )
                        }

                        // Row 4: Action Bar (Undo, Redo, Clear, Save PNG, Pin, Hide)
                        LazyRow(
                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            item {
                                FilledTonalButton(
                                    enabled = annotationStrokes.isNotEmpty(),
                                    onClick = {
                                        if (annotationStrokes.isNotEmpty()) {
                                            annotationRedo.add(annotationStrokes.removeAt(annotationStrokes.lastIndex))
                                            client.sendControlCommand("annotation_undo")
                                        }
                                    },
                                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp)
                                ) { Text("↩ ${tr("undo")}", fontSize = 12.sp) }
                            }
                            item {
                                FilledTonalButton(
                                    enabled = annotationRedo.isNotEmpty(),
                                    onClick = {
                                        if (annotationRedo.isNotEmpty()) {
                                            annotationStrokes.add(annotationRedo.removeAt(annotationRedo.lastIndex))
                                            client.sendControlCommand("annotation_redo")
                                        }
                                    },
                                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp)
                                ) { Text("↪ ${tr("redo")}", fontSize = 12.sp) }
                            }
                            item {
                                FilledTonalButton(
                                    enabled = annotationStrokes.isNotEmpty(),
                                    onClick = {
                                        annotationStrokes.clear()
                                        annotationRedo.clear()
                                        client.sendControlCommand("annotation_clear")
                                    },
                                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp)
                                ) { Text("🗑 ${tr("clear")}", fontSize = 12.sp) }
                            }
                            item {
                                FilledTonalButton(
                                    onClick = {
                                        runCatching {
                                            val file = WhiteboardExporter.exportAnnotatedDisplayToPng(
                                                context,
                                                latestFrame,
                                                annotationStrokes.toList()
                                            )
                                            Toast.makeText(context, "Saved PNG: ${file.name}", Toast.LENGTH_LONG).show()
                                        }.onFailure { err ->
                                            Toast.makeText(context, "Export failed: ${err.message}", Toast.LENGTH_LONG).show()
                                        }
                                    },
                                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp)
                                ) { Text("💾 ${tr("save_png")}", fontSize = 12.sp) }
                            }
                            item {
                                FilterChip(
                                    selected = pinAnnotateDock,
                                    onClick = { pinAnnotateDock = !pinAnnotateDock },
                                    label = { Text(if (pinAnnotateDock) "📌 Pinned" else "📌 Pin", fontSize = 11.sp) }
                                )
                            }
                            item {
                                OutlinedButton(
                                    onClick = { showAnnotateDock = false },
                                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp)
                                ) { Text("Hide", fontSize = 12.sp) }
                            }
                        }
                    }
                }
            }
        }
    }

    if (showKeyboardDialog) {
        var textToSend by remember { mutableStateOf("") }
        AlertDialog(
            onDismissRequest = { showKeyboardDialog = false },
            title = { Text(tr("send_text")) },
            text = {
                OutlinedTextField(
                    value = textToSend,
                    onValueChange = { textToSend = it },
                    label = { Text("Arabic / English Unicode Text") },
                    modifier = Modifier.fillMaxWidth()
                )
            },
            confirmButton = {
                Button(onClick = {
                    client.sendText(textToSend)
                    showKeyboardDialog = false
                }) { Text("Send") }
            },
            dismissButton = {
                TextButton(onClick = { showKeyboardDialog = false }) { Text(tr("cancel")) }
            }
        )
    }
}

private fun androidx.compose.ui.graphics.drawscope.DrawScope.drawStrokeVector(
    stroke: DrawingStroke,
    opaqueEraser: Boolean
) {
    if (stroke.points.isEmpty()) return
    if (stroke.tool == DrawTool.ERASER && !opaqueEraser) return

    val drawCol = when (stroke.tool) {
        DrawTool.ERASER -> Color.White
        DrawTool.HIGHLIGHTER -> Color(stroke.colorArgb).copy(alpha = 0.42f)
        DrawTool.LASER -> Color.Red.copy(alpha = 0.85f)
        else -> Color(stroke.colorArgb)
    }
    val widthPx = stroke.strokeWidth * if (stroke.tool == DrawTool.HIGHLIGHTER) 2.8f else 1f
    val first = stroke.points.first()
    val last = stroke.points.last()

    when (stroke.tool) {
        DrawTool.LINE -> drawLine(
            drawCol,
            Offset(first.x * size.width, first.y * size.height),
            Offset(last.x * size.width, last.y * size.height),
            strokeWidth = widthPx,
            cap = StrokeCap.Round
        )
        DrawTool.ARROW -> {
            val p1 = Offset(first.x * size.width, first.y * size.height)
            val p2 = Offset(last.x * size.width, last.y * size.height)
            drawLine(drawCol, p1, p2, strokeWidth = widthPx, cap = StrokeCap.Round)
            val angle = atan2((p2.y - p1.y).toDouble(), (p2.x - p1.x).toDouble())
            val head = 28.0
            drawLine(drawCol, p2, Offset((p2.x - head * cos(angle - Math.PI / 6)).toFloat(), (p2.y - head * sin(angle - Math.PI / 6)).toFloat()), strokeWidth = widthPx, cap = StrokeCap.Round)
            drawLine(drawCol, p2, Offset((p2.x - head * cos(angle + Math.PI / 6)).toFloat(), (p2.y - head * sin(angle + Math.PI / 6)).toFloat()), strokeWidth = widthPx, cap = StrokeCap.Round)
        }
        DrawTool.RECTANGLE -> drawRect(
            color = drawCol,
            topLeft = Offset(minOf(first.x, last.x) * size.width, minOf(first.y, last.y) * size.height),
            size = Size(kotlin.math.abs(last.x - first.x) * size.width, kotlin.math.abs(last.y - first.y) * size.height),
            style = Stroke(width = widthPx)
        )
        DrawTool.ELLIPSE -> drawOval(
            color = drawCol,
            topLeft = Offset(minOf(first.x, last.x) * size.width, minOf(first.y, last.y) * size.height),
            size = Size(kotlin.math.abs(last.x - first.x) * size.width, kotlin.math.abs(last.y - first.y) * size.height),
            style = Stroke(width = widthPx)
        )
        DrawTool.LASER -> drawCircle(
            Color.Red,
            radius = 14f,
            center = Offset(last.x * size.width, last.y * size.height)
        )
        else -> {
            val path = Path().apply {
                moveTo(first.x * size.width, first.y * size.height)
                stroke.points.drop(1).forEach { pt -> lineTo(pt.x * size.width, pt.y * size.height) }
            }
            drawPath(path, drawCol, style = Stroke(width = widthPx, cap = StrokeCap.Round, join = StrokeJoin.Round))
        }
    }
}

@Composable
private fun WhiteboardScreen(
    context: Context,
    client: NextPadClient,
    tr: (String) -> String
) {
    val pages = remember { mutableStateListOf(mutableStateListOf<DrawingStroke>()) }
    var pageIndex by remember { mutableIntStateOf(0) }
    val redoStack = remember { mutableStateListOf<DrawingStroke>() }

    var activeTool by remember { mutableStateOf(DrawTool.PEN) }
    var activeColor by remember { mutableStateOf(SettingsRepository.whiteboardPalette[0]) }
    var brushWidth by remember { mutableFloatStateOf(8f) }
    var currentPoints by remember { mutableStateOf<List<StrokePoint>>(emptyList()) }
    var canvasSize by remember { mutableStateOf(IntSize(1, 1)) }

    val activeStrokes = pages[pageIndex]

    Column(Modifier.fillMaxSize()) {
        // Whiteboard Toolbar
        LazyRow(
            modifier = Modifier
                .fillMaxWidth()
                .background(MaterialTheme.colorScheme.surface)
                .padding(8.dp),
            horizontalArrangement = Arrangement.spacedBy(6.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            items(DrawTool.entries) { tool ->
                FilterChip(
                    selected = activeTool == tool,
                    onClick = { activeTool = tool },
                    label = { Text(tool.name.lowercase().replaceFirstChar { it.uppercase() }, fontSize = 11.sp) }
                )
            }
        }

        // Color Palette & Actions
        LazyRow(
            modifier = Modifier
                .fillMaxWidth()
                .background(MaterialTheme.colorScheme.surfaceVariant)
                .padding(horizontal = 8.dp, vertical = 6.dp),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            items(SettingsRepository.whiteboardPalette) { col ->
                Box(
                    modifier = Modifier
                        .size(28.dp)
                        .clip(CircleShape)
                        .background(col)
                        .border(if (activeColor == col) 3.dp else 1.dp, MaterialTheme.colorScheme.primary, CircleShape)
                        .clickable { activeColor = col }
                )
            }
            item {
                FilledTonalButton(onClick = {
                    if (activeStrokes.isNotEmpty()) redoStack.add(activeStrokes.removeAt(activeStrokes.lastIndex))
                }) { Text("Undo") }
            }
            item {
                FilledTonalButton(onClick = {
                    if (redoStack.isNotEmpty()) activeStrokes.add(redoStack.removeAt(redoStack.lastIndex))
                }) { Text("Redo") }
            }
            item {
                FilledTonalButton(onClick = {
                    pages.add(mutableStateListOf())
                    pageIndex = pages.lastIndex
                }) { Text("Page ${pageIndex + 1}/${pages.size} +") }
            }
            item {
                FilledTonalButton(onClick = {
                    val file = WhiteboardExporter.exportPageToPng(context, activeStrokes.toList())
                    Toast.makeText(context, "Saved PNG: ${file.name}", Toast.LENGTH_LONG).show()
                }) { Text(tr("export_png")) }
            }
            item {
                FilledTonalButton(onClick = {
                    val file = WhiteboardExporter.exportPagesToPdf(context, pages.map { it.toList() })
                    Toast.makeText(context, "Saved PDF: ${file.name}", Toast.LENGTH_LONG).show()
                }) { Text(tr("export_pdf")) }
            }
        }

        Row(
            Modifier.fillMaxWidth().padding(horizontal = 12.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Text("Brush: ${brushWidth.toInt()}px", fontSize = 12.sp)
            Slider(value = brushWidth, onValueChange = { brushWidth = it }, valueRange = 2f..36f, modifier = Modifier.weight(1f))
            TextButton(onClick = { activeStrokes.clear(); redoStack.clear() }) { Text(tr("clear")) }
        }

        // Drawing Canvas
        Canvas(
            modifier = Modifier
                .fillMaxSize()
                .background(Color.White)
                .onSizeChanged { canvasSize = it }
                .pointerInput(activeTool, activeColor, brushWidth, pageIndex) {
                    detectDragGestures(
                        onDragStart = { offset ->
                            val nx = (offset.x / canvasSize.width.coerceAtLeast(1)).coerceIn(0f, 1f)
                            val ny = (offset.y / canvasSize.height.coerceAtLeast(1)).coerceIn(0f, 1f)
                            currentPoints = listOf(StrokePoint(nx, ny, 1f))
                            redoStack.clear()
                        },
                        onDrag = { change, _ ->
                            val nx = (change.position.x / canvasSize.width.coerceAtLeast(1)).coerceIn(0f, 1f)
                            val ny = (change.position.y / canvasSize.height.coerceAtLeast(1)).coerceIn(0f, 1f)
                            if (activeTool == DrawTool.LASER) {
                                client.sendControlCommand("laser", mapOf("x" to nx.toString(), "y" to ny.toString()))
                            }
                            currentPoints = currentPoints + StrokePoint(nx, ny, 1f)
                        },
                        onDragEnd = {
                            if (currentPoints.isNotEmpty() && activeTool != DrawTool.LASER) {
                                activeStrokes.add(
                                    DrawingStroke(
                                        tool = activeTool,
                                        colorArgb = activeColor.toArgb().toLong() and 0xFFFFFFFFL,
                                        strokeWidth = brushWidth,
                                        points = currentPoints
                                    )
                                )
                            }
                            currentPoints = emptyList()
                        }
                    )
                }
        ) {
            val allStrokes = activeStrokes + if (currentPoints.isNotEmpty()) {
                listOf(DrawingStroke(activeTool, activeColor.toArgb().toLong() and 0xFFFFFFFFL, brushWidth, currentPoints))
            } else emptyList()

            allStrokes.forEach { stroke ->
                drawStrokeVector(stroke, opaqueEraser = true)
            }
        }
    }
}

@Composable
private fun TouchpadScreen(
    settings: ClientSettings,
    client: NextPadClient,
    tr: (String) -> String
) {
    var dragLocked by remember { mutableStateOf(false) }

    Column(
        modifier = Modifier.fillMaxSize().padding(12.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp)
    ) {
        // Multi-touch Gesture Quick Bar
        LazyRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            item { FilledTonalButton(onClick = { client.sendControlCommand("gesture", mapOf("name" to "three_finger_up")) }) { Text("Task View") } }
            item { FilledTonalButton(onClick = { client.sendControlCommand("gesture", mapOf("name" to "three_finger_down")) }) { Text("Desktop") } }
            item { FilledTonalButton(onClick = { client.sendControlCommand("gesture", mapOf("name" to "four_finger_left")) }) { Text("Prev Desk") } }
            item { FilledTonalButton(onClick = { client.sendControlCommand("gesture", mapOf("name" to "four_finger_right")) }) { Text("Next Desk") } }
            item { FilledTonalButton(onClick = { client.sendPointer(PointerEventPacket(PointerAction.PINCH_ZOOM, scrollDelta = 1f)) }) { Text("Zoom +") } }
            item { FilledTonalButton(onClick = { client.sendPointer(PointerEventPacket(PointerAction.PINCH_ZOOM, scrollDelta = -1f)) }) { Text("Zoom -") } }
        }

        // Main Trackpad Surface
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .weight(1f)
                .clip(RoundedCornerShape(16.dp))
                .background(MaterialTheme.colorScheme.surface)
                .border(1.dp, MaterialTheme.colorScheme.outlineVariant, RoundedCornerShape(16.dp))
                .pointerInput(settings.pointerSensitivity) {
                    detectTapGestures(
                        onTap = {
                            client.sendPointer(PointerEventPacket(PointerAction.BUTTON_DOWN, PointerButton.LEFT))
                            client.sendPointer(PointerEventPacket(PointerAction.BUTTON_UP, PointerButton.LEFT))
                        },
                        onDoubleTap = {
                            repeat(2) {
                                client.sendPointer(PointerEventPacket(PointerAction.BUTTON_DOWN, PointerButton.LEFT))
                                client.sendPointer(PointerEventPacket(PointerAction.BUTTON_UP, PointerButton.LEFT))
                            }
                        },
                        onLongPress = {
                            client.sendPointer(PointerEventPacket(PointerAction.BUTTON_DOWN, PointerButton.RIGHT))
                            client.sendPointer(PointerEventPacket(PointerAction.BUTTON_UP, PointerButton.RIGHT))
                        }
                    )
                }
                .pointerInput(settings.pointerSensitivity) {
                    detectDragGestures { _, dragAmount ->
                        client.sendPointer(
                            PointerEventPacket(
                                action = PointerAction.RELATIVE_MOVE,
                                deltaX = dragAmount.x * settings.pointerSensitivity,
                                deltaY = dragAmount.y * settings.pointerSensitivity
                            )
                        )
                    }
                },
            contentAlignment = Alignment.Center
        ) {
            Text(
                "Slide to Move • Tap = Click • Double-Tap = Double-Click • Long Press = Right Click",
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                fontSize = 13.sp,
                modifier = Modifier.padding(16.dp)
            )
        }

        // Scroll Strip
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
            FilledTonalButton(
                onClick = { client.sendPointer(PointerEventPacket(PointerAction.VERTICAL_SCROLL, scrollDelta = 2f)) },
                modifier = Modifier.weight(1f)
            ) { Text("Scroll Up ▲") }
            FilledTonalButton(
                onClick = { client.sendPointer(PointerEventPacket(PointerAction.VERTICAL_SCROLL, scrollDelta = -2f)) },
                modifier = Modifier.weight(1f)
            ) { Text("Scroll Down ▼") }
        }

        // Mouse Buttons
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
            Button(
                onClick = {
                    client.sendPointer(PointerEventPacket(PointerAction.BUTTON_DOWN, PointerButton.LEFT))
                    client.sendPointer(PointerEventPacket(PointerAction.BUTTON_UP, PointerButton.LEFT))
                },
                modifier = Modifier.weight(1f).height(52.dp)
            ) { Text(tr("left_click")) }

            FilterChip(
                selected = dragLocked,
                onClick = {
                    dragLocked = !dragLocked
                    client.sendPointer(
                        PointerEventPacket(
                            if (dragLocked) PointerAction.BUTTON_DOWN else PointerAction.BUTTON_UP,
                            PointerButton.LEFT
                        )
                    )
                },
                label = { Text(tr("drag_lock")) }
            )

            OutlinedButton(
                onClick = {
                    client.sendPointer(PointerEventPacket(PointerAction.BUTTON_DOWN, PointerButton.RIGHT))
                    client.sendPointer(PointerEventPacket(PointerAction.BUTTON_UP, PointerButton.RIGHT))
                },
                modifier = Modifier.weight(1f).height(52.dp)
            ) { Text(tr("right_click")) }
        }
    }
}

@Composable
private fun ControlDeckScreen(
    buttons: List<DeckButton>,
    onTrigger: (DeckButton) -> Unit,
    onUpdateButtons: (List<DeckButton>) -> Unit,
    tr: (String) -> String
) {
    var showAddDialog by remember { mutableStateOf(false) }

    Column(Modifier.fillMaxSize().padding(12.dp)) {
        Row(
            Modifier.fillMaxWidth().padding(bottom = 10.dp),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Text(tr("nav_controls"), fontSize = 22.sp, fontWeight = FontWeight.Bold)
            Button(onClick = { showAddDialog = true }) { Text(tr("add_shortcut")) }
        }

        LazyVerticalGrid(
            columns = GridCells.Adaptive(minSize = 140.dp),
            contentPadding = PaddingValues(4.dp),
            horizontalArrangement = Arrangement.spacedBy(10.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp)
        ) {
            items(buttons, key = { it.id }) { btn ->
                val cfg = LocalUiStyleConfig.current
                val tileColor = Color(btn.colorHex)
                Surface(
                    modifier = Modifier
                        .height(108.dp)
                        .clickable { onTrigger(btn) },
                    shape = RoundedCornerShape(cfg.cornerRadius),
                    color = if (cfg.style == UiStyle.APPLE_GLASS) tileColor.copy(alpha = 0.78f) else tileColor,
                    border = androidx.compose.foundation.BorderStroke(
                        1.dp,
                        Color.White.copy(alpha = if (cfg.style == UiStyle.APPLE_GLASS) 0.38f else 0.16f)
                    ),
                    shadowElevation = if (cfg.style == UiStyle.CLASSIC) 0.dp else 4.dp
                ) {
                    Column(
                        modifier = Modifier.fillMaxSize().padding(14.dp),
                        verticalArrangement = Arrangement.SpaceBetween
                    ) {
                        Text(btn.icon, fontSize = 24.sp)
                        Column {
                            Text(btn.label, color = Color.White, fontWeight = FontWeight.Bold, fontSize = 15.sp)
                            Text(btn.shortcut, color = Color.White.copy(alpha = 0.88f), fontSize = 11.sp)
                        }
                    }
                }
            }
        }
    }

    if (showAddDialog) {
        var label by remember { mutableStateOf("") }
        var shortcut by remember { mutableStateOf("Ctrl+Shift+B") }
        AlertDialog(
            onDismissRequest = { showAddDialog = false },
            title = { Text(tr("add_shortcut")) },
            text = {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedTextField(value = label, onValueChange = { label = it }, label = { Text("Label") })
                    OutlinedTextField(value = shortcut, onValueChange = { shortcut = it }, label = { Text("Shortcut (e.g. Ctrl+S)") })
                }
            },
            confirmButton = {
                Button(
                    enabled = label.isNotBlank() && shortcut.isNotBlank(),
                    onClick = {
                        onUpdateButtons(buttons + DeckButton(label = label.trim(), icon = "⚡", shortcut = shortcut.trim()))
                        showAddDialog = false
                    }
                ) { Text("Add") }
            },
            dismissButton = { TextButton(onClick = { showAddDialog = false }) { Text(tr("cancel")) } }
        )
    }
}

@Composable
private fun SettingsScreen(
    settings: ClientSettings,
    telemetry: com.nextpad.client.transport.ClientTelemetry,
    updateHistory: List<ReleaseHistoryItem>,
    availableUpdate: ReleaseHistoryItem?,
    updateStatusText: String,
    checkingUpdates: Boolean,
    downloadingUpdate: Boolean,
    downloadProgress: Float,
    onSettingsChange: (ClientSettings) -> Unit,
    onCheckUpdates: () -> Unit,
    onAcceptUpdate: (ReleaseHistoryItem) -> Unit,
    onLaunchOnboarding: () -> Unit,
    onExitApp: () -> Unit,
    onOpenUrl: (String) -> Unit,
    tr: (String) -> String
) {
    LazyColumn(
        modifier = Modifier.fillMaxSize().padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        item { Text(tr("nav_settings"), fontSize = 24.sp, fontWeight = FontWeight.Bold) }

        // Customize Your UI Studio Card (Apple Glass + Accents + Corners + Density + Theme)
        item {
            NextPadSurfaceCard {
                Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    Row(
                        Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Text("✨ ${tr("customize_ui")}", fontWeight = FontWeight.Bold, fontSize = 17.sp, color = MaterialTheme.colorScheme.primary)
                        Text(
                            if (settings.uiStyle == UiStyle.APPLE_GLASS) tr("apple_glass") else settings.uiStyle.name,
                            fontSize = 11.sp,
                            fontWeight = FontWeight.SemiBold,
                            color = MaterialTheme.colorScheme.primary
                        )
                    }

                    Text(tr("ui_style"), fontWeight = FontWeight.SemiBold, fontSize = 13.sp)
                    LazyRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        items(UiStyle.entries) { style ->
                            val label = when (style) {
                                UiStyle.APPLE_GLASS -> "✨ ${tr("apple_glass")}"
                                UiStyle.CLASSIC -> "◻️ Classic"
                                UiStyle.ELEVATED -> "💎 Elevated"
                            }
                            FilterChip(
                                selected = settings.uiStyle == style,
                                onClick = { onSettingsChange(settings.copy(uiStyle = style)) },
                                label = { Text(label) }
                            )
                        }
                    }

                    Text(tr("accent_color"), fontWeight = FontWeight.SemiBold, fontSize = 13.sp)
                    LazyRow(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        items(UiAccent.entries) { accent ->
                            val selected = settings.uiAccent == accent
                            val dotColor = Color(accent.darkColor)
                            Box(
                                modifier = Modifier
                                    .size(34.dp)
                                    .clip(CircleShape)
                                    .background(dotColor)
                                    .border(
                                        if (selected) 3.dp else 1.dp,
                                        if (selected) Color.White else dotColor.copy(alpha = 0.5f),
                                        CircleShape
                                    )
                                    .clickable { onSettingsChange(settings.copy(uiAccent = accent)) },
                                contentAlignment = Alignment.Center
                            ) {
                                if (selected) {
                                    Text("✓", color = Color.White, fontWeight = FontWeight.Bold, fontSize = 14.sp)
                                }
                            }
                        }
                    }

                    Text(tr("corner_style"), fontWeight = FontWeight.SemiBold, fontSize = 13.sp)
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        UiCorner.entries.forEach { corner ->
                            FilterChip(
                                selected = settings.uiCorner == corner,
                                onClick = { onSettingsChange(settings.copy(uiCorner = corner)) },
                                label = { Text(corner.label, fontSize = 12.sp) }
                            )
                        }
                    }

                    Text(tr("layout_density"), fontWeight = FontWeight.SemiBold, fontSize = 13.sp)
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        UiDensity.entries.forEach { density ->
                            FilterChip(
                                selected = settings.uiDensity == density,
                                onClick = { onSettingsChange(settings.copy(uiDensity = density)) },
                                label = { Text(density.label, fontSize = 12.sp) }
                            )
                        }
                    }

                    Text(tr("theme"), fontWeight = FontWeight.SemiBold, fontSize = 13.sp)
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        ThemeMode.entries.forEach { mode ->
                            FilterChip(
                                selected = settings.themeMode == mode,
                                onClick = { onSettingsChange(settings.copy(themeMode = mode)) },
                                label = { Text(mode.name) }
                            )
                        }
                    }
                }
            }
        }

        item {
            NextPadSurfaceCard {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text(tr("language"), fontWeight = FontWeight.SemiBold)
                    LazyRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        items(StringsCatalog.languages) { lang ->
                            FilterChip(
                                selected = settings.languageCode == lang.code,
                                onClick = { onSettingsChange(settings.copy(languageCode = lang.code)) },
                                label = { Text(lang.label) }
                            )
                        }
                    }
                }
            }
        }

        item {
            NextPadSurfaceCard {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text(tr("transport"), fontWeight = FontWeight.SemiBold)
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        TransportMode.entries.forEach { mode ->
                            FilterChip(
                                selected = settings.transportMode == mode,
                                onClick = { onSettingsChange(settings.copy(transportMode = mode)) },
                                label = { Text(mode.name.replace('_', ' ')) }
                            )
                        }
                    }

                    Spacer(Modifier.height(6.dp))
                    Text("Target Refresh Rate: ${settings.targetFps} Hz", fontWeight = FontWeight.SemiBold)
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        listOf(60, 90, 120, 144).forEach { fps ->
                            FilterChip(
                                selected = settings.targetFps == fps,
                                onClick = { onSettingsChange(settings.copy(targetFps = fps)) },
                                label = { Text("${fps}Hz") }
                            )
                        }
                    }

                    Spacer(Modifier.height(6.dp))
                    Text("🔄 ${tr("orientation_mode")}", fontWeight = FontWeight.SemiBold)
                    LazyRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        items(ScreenOrientationMode.entries) { mode ->
                            val labelKey = when (mode) {
                                ScreenOrientationMode.AUTO_LANDSCAPE -> "orient_auto_land"
                                ScreenOrientationMode.FREE_ROTATE -> "orient_free"
                                ScreenOrientationMode.LANDSCAPE -> "orient_landscape"
                                ScreenOrientationMode.PORTRAIT -> "orient_portrait"
                            }
                            FilterChip(
                                selected = settings.orientationMode == mode,
                                onClick = { onSettingsChange(settings.copy(orientationMode = mode)) },
                                label = { Text(tr(labelKey), fontSize = 12.sp) }
                            )
                        }
                    }

                    Row(
                        Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Text(tr("run_in_background"), fontSize = 13.sp, modifier = Modifier.weight(1f))
                        Switch(
                            checked = settings.runInBackground,
                            onCheckedChange = { enabled ->
                                onSettingsChange(settings.copy(runInBackground = enabled))
                            }
                        )
                    }

                    Row(
                        Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Text(tr("palm_rejection"))
                        Switch(
                            checked = settings.palmRejection,
                            onCheckedChange = { onSettingsChange(settings.copy(palmRejection = it)) }
                        )
                    }

                    Text("Pressure Gamma: ${"%.2f".format(settings.pressureGamma)}", fontSize = 13.sp)
                    Slider(
                        value = settings.pressureGamma,
                        onValueChange = { onSettingsChange(settings.copy(pressureGamma = it)) },
                        valueRange = 0.4f..2.4f
                    )
                }
            }
        }

        item {
            Card(colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surface)) {
                Column(Modifier.padding(16.dp).fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    Text(tr("diagnostics"), fontWeight = FontWeight.SemiBold)
                    Text("FPS: ${"%.1f".format(telemetry.fps)}  |  RTT: ${"%.1f".format(telemetry.transportRttMs)} ms", fontSize = 12.sp)
                    Text("Decode: ${"%.1f".format(telemetry.decodeMs)} ms  |  Battery: ${telemetry.batteryPercent}% (${telemetry.temperatureC}°C)", fontSize = 12.sp)
                    Text("Device ID: ${settings.deviceId}", fontSize = 12.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
                    Spacer(Modifier.height(8.dp))
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                        OutlinedButton(
                            onClick = onLaunchOnboarding,
                            modifier = Modifier.weight(1f)
                        ) { Text("Setup Guide", fontSize = 12.sp) }
                        Button(
                            onClick = onExitApp,
                            modifier = Modifier.weight(1f),
                            colors = androidx.compose.material3.ButtonDefaults.buttonColors(
                                containerColor = MaterialTheme.colorScheme.error
                            )
                        ) { Text(tr("exit_app"), fontSize = 12.sp, maxLines = 1) }
                    }
                }
            }
        }

        // Updates & Update History Card
        item {
            Card(colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surface)) {
                Column(Modifier.padding(16.dp).fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text(tr("updates_title"), fontWeight = FontWeight.Bold, fontSize = 16.sp)
                    Text(updateStatusText, fontSize = 12.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)

                    Row(
                        Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Text(tr("auto_updates"), fontSize = 13.sp, modifier = Modifier.weight(1f))
                        Switch(
                            checked = settings.autoCheckUpdates,
                            onCheckedChange = { onSettingsChange(settings.copy(autoCheckUpdates = it)) }
                        )
                    }

                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                        FilledTonalButton(
                            enabled = !checkingUpdates && !downloadingUpdate,
                            onClick = onCheckUpdates,
                            modifier = Modifier.weight(1f)
                        ) { Text(if (checkingUpdates) "..." else tr("check_updates")) }

                        if (availableUpdate != null) {
                            Button(
                                enabled = !downloadingUpdate,
                                onClick = { onAcceptUpdate(availableUpdate) },
                                modifier = Modifier.weight(1f)
                            ) { Text(tr("accept_update")) }
                        }
                    }

                    if (downloadingUpdate) {
                        LinearProgressIndicator(
                            progress = { downloadProgress },
                            modifier = Modifier.fillMaxWidth()
                        )
                    }

                    Spacer(Modifier.height(4.dp))
                    Text(tr("update_history"), fontWeight = FontWeight.SemiBold, fontSize = 14.sp)
                    updateHistory.forEach { rel ->
                        val current = ProtocolConstants.APP_VERSION
                        val badge = when {
                            UpdateLogic.isNewerVersion(rel.version, current) -> "NEW"
                            UpdateLogic.normalizeVersion(rel.version) == UpdateLogic.normalizeVersion(current) -> "INSTALLED"
                            else -> "PREVIOUS"
                        }
                        Column(
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(RoundedCornerShape(10.dp))
                                .background(MaterialTheme.colorScheme.surfaceVariant)
                                .padding(10.dp),
                            verticalArrangement = Arrangement.spacedBy(3.dp)
                        ) {
                            Row(
                                Modifier.fillMaxWidth(),
                                horizontalArrangement = Arrangement.SpaceBetween
                            ) {
                                Text("${rel.tagName}  [$badge]", fontWeight = FontWeight.Bold, fontSize = 13.sp)
                                Text(rel.publishedAt, fontSize = 11.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
                            }
                            Text(rel.title, fontWeight = FontWeight.Medium, fontSize = 12.sp)
                            Text(rel.releaseNotes, fontSize = 11.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
                        }
                    }
                }
            }
        }

        // About & Developers Card (Abdalrahman Othman + Antigravity)
        item {
            NextPadSurfaceCard {
                Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                    Row(
                        Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(10.dp),
                            modifier = Modifier.weight(1f)
                        ) {
                            Image(
                                painter = painterResource(id = R.drawable.nextpad_logo),
                                contentDescription = "NEXTPAD Logo",
                                modifier = Modifier.size(34.dp).clip(RoundedCornerShape(9.dp))
                            )
                            Text(
                                tr("about_title"),
                                fontWeight = FontWeight.Bold,
                                fontSize = 16.sp,
                                color = MaterialTheme.colorScheme.primary
                            )
                        }
                        Surface(
                            shape = RoundedCornerShape(999.dp),
                            color = MaterialTheme.colorScheme.primary.copy(alpha = 0.14f)
                        ) {
                            Text(
                                "v${ProtocolConstants.APP_VERSION} • MIT",
                                modifier = Modifier.padding(horizontal = 10.dp, vertical = 4.dp),
                                fontSize = 11.sp,
                                fontWeight = FontWeight.Bold,
                                color = MaterialTheme.colorScheme.primary
                            )
                        }
                    }

                    Text(
                        tr("about_subtitle"),
                        fontSize = 12.sp,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )

                    // Developer 1: Abdalrahman Othman
                    Surface(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clickable { onOpenUrl("https://github.com/AbdalrahmanOthman01") },
                        shape = RoundedCornerShape(16.dp),
                        color = MaterialTheme.colorScheme.surfaceVariant.copy(alpha = 0.65f),
                        border = androidx.compose.foundation.BorderStroke(
                            1.dp,
                            MaterialTheme.colorScheme.primary.copy(alpha = 0.25f)
                        )
                    ) {
                        Row(
                            modifier = Modifier.padding(12.dp),
                            horizontalArrangement = Arrangement.spacedBy(12.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Image(
                                painter = painterResource(id = R.drawable.dev_abdalrahman),
                                contentDescription = "Abdalrahman Othman",
                                contentScale = ContentScale.Crop,
                                modifier = Modifier
                                    .size(64.dp)
                                    .clip(RoundedCornerShape(16.dp))
                                    .border(
                                        2.dp,
                                        MaterialTheme.colorScheme.primary.copy(alpha = 0.7f),
                                        RoundedCornerShape(16.dp)
                                    )
                            )
                            Column(
                                modifier = Modifier.weight(1f),
                                verticalArrangement = Arrangement.spacedBy(3.dp)
                            ) {
                                Text(
                                    "Abdalrahman Othman",
                                    fontWeight = FontWeight.Bold,
                                    fontSize = 15.sp
                                )
                                Text(
                                    tr("dev1_role"),
                                    fontSize = 11.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    color = MaterialTheme.colorScheme.primary
                                )
                                Text(
                                    tr("dev1_bio"),
                                    fontSize = 11.sp,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant
                                )
                                Text(
                                    "@AbdalrahmanOthman01 ↗",
                                    fontSize = 11.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    color = MaterialTheme.colorScheme.primary
                                )
                            }
                        }
                    }

                    // Developer 2: Antigravity
                    Surface(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clickable { onOpenUrl("https://github.com/AbdalrahmanOthman01/NextPad") },
                        shape = RoundedCornerShape(16.dp),
                        color = MaterialTheme.colorScheme.surfaceVariant.copy(alpha = 0.65f),
                        border = androidx.compose.foundation.BorderStroke(
                            1.dp,
                            Color(0xFF6366F1).copy(alpha = 0.30f)
                        )
                    ) {
                        Row(
                            modifier = Modifier.padding(12.dp),
                            horizontalArrangement = Arrangement.spacedBy(12.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Image(
                                painter = painterResource(id = R.drawable.ic_antigravity_logo),
                                contentDescription = "Antigravity Logo",
                                contentScale = ContentScale.Crop,
                                modifier = Modifier
                                    .size(64.dp)
                                    .clip(RoundedCornerShape(16.dp))
                                    .border(
                                        2.dp,
                                        Color(0xFF6366F1).copy(alpha = 0.7f),
                                        RoundedCornerShape(16.dp)
                                    )
                            )
                            Column(
                                modifier = Modifier.weight(1f),
                                verticalArrangement = Arrangement.spacedBy(3.dp)
                            ) {
                                Text(
                                    "Antigravity",
                                    fontWeight = FontWeight.Bold,
                                    fontSize = 15.sp
                                )
                                Text(
                                    tr("dev2_role"),
                                    fontSize = 11.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    color = Color(0xFF818CF8)
                                )
                                Text(
                                    tr("dev2_bio"),
                                    fontSize = 11.sp,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant
                                )
                                Text(
                                    "Google DeepMind • Agentic AI ↗",
                                    fontSize = 11.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    color = Color(0xFF818CF8)
                                )
                            }
                        }
                    }

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        FilledTonalButton(
                            onClick = { onOpenUrl("https://abdalrahmanothman01.github.io/NextPad/") },
                            modifier = Modifier.weight(1f)
                        ) { Text("🌐 ${tr("open_website")}", fontSize = 12.sp) }
                        OutlinedButton(
                            onClick = { onOpenUrl("https://github.com/AbdalrahmanOthman01/NextPad") },
                            modifier = Modifier.weight(1f)
                        ) { Text("⭐ ${tr("open_github")}", fontSize = 12.sp) }
                    }
                }
            }
        }
    }
}
