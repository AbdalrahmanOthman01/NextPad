package com.nextpad.client.transport

import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.os.BatteryManager
import android.os.Build
import com.nextpad.client.model.ClientSettings
import com.nextpad.client.model.DiscoveredHost
import com.nextpad.client.protocol.MessageType
import com.nextpad.client.protocol.PairingCrypto
import com.nextpad.client.protocol.PointerEventPacket
import com.nextpad.client.protocol.ProtocolConstants
import com.nextpad.client.protocol.ProtocolFrame
import com.nextpad.client.protocol.StylusEventPacket
import com.nextpad.client.protocol.VideoFramePacket
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.OutputStream
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Socket
import java.nio.ByteBuffer
import java.nio.ByteOrder

enum class ConnectionState { DISCONNECTED, CONNECTING, PAIRING_REQUIRED, CONNECTED }

data class RemoteMonitor(
    val index: Int,
    val name: String,
    val width: Int,
    val height: Int,
    val refreshRateHz: Int,
    val isPrimary: Boolean,
    val isVirtual: Boolean
)

data class ClientTelemetry(
    val fps: Float = 0f,
    val decodeMs: Float = 0f,
    val transportRttMs: Float = 0f,
    val hostName: String = "",
    val virtualDisplayStatus: String = "",
    val lastError: String = "",
    val batteryPercent: Int = 100,
    val temperatureC: Float = 0f
)

class NextPadClient(
    private val context: Context,
    private val onTokenIssued: (String) -> Unit
) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private var connectionJob: Job? = null
    private var heartbeatJob: Job? = null

    @Volatile private var socket: Socket? = null
    @Volatile private var outputStream: OutputStream? = null
    private val sendLock = Any()

    @Volatile private var pendingChallengeHex: String = ""
    @Volatile private var currentSettings: ClientSettings = ClientSettings()
    @Volatile private var currentHost: String = "127.0.0.1"
    @Volatile private var currentTransportLabel: String = "usb"
    @Volatile private var autoReconnect: Boolean = false

    private val _state = MutableStateFlow(ConnectionState.DISCONNECTED)
    val state: StateFlow<ConnectionState> = _state

    private val _latestFrame = MutableStateFlow<Bitmap?>(null)
    val latestFrame: StateFlow<Bitmap?> = _latestFrame

    private val _telemetry = MutableStateFlow(ClientTelemetry())
    val telemetry: StateFlow<ClientTelemetry> = _telemetry

    private val _discoveredHosts = MutableStateFlow<List<DiscoveredHost>>(emptyList())
    val discoveredHosts: StateFlow<List<DiscoveredHost>> = _discoveredHosts

    private val _monitors = MutableStateFlow<List<RemoteMonitor>>(emptyList())
    val monitors: StateFlow<List<RemoteMonitor>> = _monitors

    private val _activeMonitorIndex = MutableStateFlow(0)
    val activeMonitorIndex: StateFlow<Int> = _activeMonitorIndex

    private val _displayMode = MutableStateFlow("mirror")
    val displayMode: StateFlow<String> = _displayMode

    fun connectUsb(settings: ClientSettings) {
        currentTransportLabel = "usb"
        connect("127.0.0.1", settings.port, settings)
    }

    fun connectWifi(hostIp: String, settings: ClientSettings) {
        currentTransportLabel = "wifi"
        connect(hostIp.trim(), settings.port, settings)
    }

    private fun connect(host: String, port: Int, settings: ClientSettings) {
        disconnect()
        currentHost = host
        currentSettings = settings
        autoReconnect = true

        connectionJob = scope.launch {
            while (isActive && autoReconnect) {
                try {
                    _state.value = ConnectionState.CONNECTING
                    val sock = Socket()
                    sock.tcpNoDelay = true
                    sock.connect(InetSocketAddress(host, port), 3500)
                    socket = sock
                    outputStream = sock.getOutputStream()

                    sendHello(settings)
                    readLoop(sock, settings)
                } catch (ex: Exception) {
                    _telemetry.value = _telemetry.value.copy(
                        lastError = ex.message ?: "Connection lost"
                    )
                } finally {
                    closeSocketOnly()
                    if (_state.value != ConnectionState.PAIRING_REQUIRED) {
                        _state.value = ConnectionState.DISCONNECTED
                    }
                }

                if (autoReconnect) {
                    delay(2000)
                }
            }
        }
    }

    fun disconnect() {
        autoReconnect = false
        heartbeatJob?.cancel()
        connectionJob?.cancel()
        closeSocketOnly()
        _state.value = ConnectionState.DISCONNECTED
    }

    private fun closeSocketOnly() {
        heartbeatJob?.cancel()
        runCatching { socket?.close() }
        socket = null
        outputStream = null
    }

    fun submitPairingPin(pin: String) {
        val challenge = pendingChallengeHex
        if (challenge.isBlank()) return
        scope.launch {
            val proof = PairingCrypto.computeProofHex(pin.trim(), challenge)
            val json = JSONObject().apply {
                put("deviceId", currentSettings.deviceId)
                put("deviceName", "${Build.MANUFACTURER} ${Build.MODEL}")
                put("mode", "pin")
                put("proofHex", proof)
            }.toString()
            sendFrame(ProtocolFrame.fromJson(MessageType.PAIR_REQUEST, json))
        }
    }

    private fun sendHello(settings: ClientSettings) {
        val dm = context.resources.displayMetrics
        val caps = JSONObject().apply {
            put("maxRefreshRate", settings.targetFps)
            put("supportsStylus", true)
            put("supportsPressure", true)
            put("supportsTilt", true)
            put("supportsHover", true)
            put("screenWidth", dm.widthPixels)
            put("screenHeight", dm.heightPixels)
            put("transport", currentTransportLabel)
        }
        val hello = JSONObject().apply {
            put("deviceId", settings.deviceId)
            put("deviceName", "${Build.MANUFACTURER} ${Build.MODEL}")
            put("platform", "android")
            put("appVersion", ProtocolConstants.APP_VERSION)
            put("capabilities", caps)
        }.toString()
        sendFrame(ProtocolFrame.fromJson(MessageType.HELLO, hello))
    }

    private fun readLoop(sock: Socket, settings: ClientSettings) {
        val input = sock.getInputStream()
        var frameCount = 0
        var fpsWindowStart = System.nanoTime()

        while (!sock.isClosed && autoReconnect) {
            val frame = ProtocolFrame.read(input) ?: break
            when (frame.type) {
                MessageType.HELLO_ACK -> {
                    val obj = JSONObject(frame.payloadAsUtf8())
                    pendingChallengeHex = obj.optString("pairingChallengeHex", "")
                    val hostName = obj.optString("hostName", currentHost)
                    val vddStatus = obj.optString("virtualDisplayStatus", "")
                    val requiresPairing = obj.optBoolean("requiresPairing", true)
                    parseMonitorsArray(obj.optJSONArray("monitors"))
                    _telemetry.value = _telemetry.value.copy(
                        hostName = hostName,
                        virtualDisplayStatus = vddStatus,
                        lastError = ""
                    )

                    if (!requiresPairing && settings.savedToken.isNotBlank()) {
                        val proof = PairingCrypto.computeProofHex(settings.savedToken, pendingChallengeHex)
                        val req = JSONObject().apply {
                            put("deviceId", settings.deviceId)
                            put("deviceName", "${Build.MANUFACTURER} ${Build.MODEL}")
                            put("mode", "token")
                            put("proofHex", proof)
                        }.toString()
                        sendFrame(ProtocolFrame.fromJson(MessageType.PAIR_REQUEST, req))
                    } else {
                        _state.value = ConnectionState.PAIRING_REQUIRED
                    }
                }

                MessageType.PAIR_RESPONSE -> {
                    val obj = JSONObject(frame.payloadAsUtf8())
                    val accepted = obj.optBoolean("accepted", false)
                    if (accepted) {
                        val token = obj.optString("deviceToken", "")
                        if (token.isNotBlank()) {
                            currentSettings = currentSettings.copy(savedToken = token)
                            onTokenIssued(token)
                        }
                        _state.value = ConnectionState.CONNECTED
                        sendDisplayConfig(currentSettings)
                        startHeartbeatLoop()
                    } else {
                        val reason = obj.optString("errorReason", "Pairing rejected")
                        _telemetry.value = _telemetry.value.copy(lastError = reason)
                        _state.value = ConnectionState.PAIRING_REQUIRED
                    }
                }

                MessageType.VIDEO_FRAME -> {
                    val decStart = System.nanoTime()
                    val pkt = VideoFramePacket.parse(frame.payload)
                    val bmp = BitmapFactory.decodeByteArray(pkt.encodedData, 0, pkt.encodedData.size)
                    val decMs = (System.nanoTime() - decStart) / 1_000_000f
                    if (bmp != null) {
                        _latestFrame.value = bmp
                        frameCount++
                        val now = System.nanoTime()
                        val elapsedSec = (now - fpsWindowStart) / 1_000_000_000f
                        if (elapsedSec >= 1.0f) {
                            val fps = frameCount / elapsedSec
                            frameCount = 0
                            fpsWindowStart = now
                            _telemetry.value = _telemetry.value.copy(
                                fps = fps,
                                decodeMs = decMs
                            )
                        }
                    }
                }

                MessageType.HEARTBEAT_PONG -> {
                    if (frame.payload.size >= 16) {
                        val bb = ByteBuffer.wrap(frame.payload).order(ByteOrder.LITTLE_ENDIAN)
                        val sentUs = bb.getLong(0)
                        val nowUs = System.currentTimeMillis() * 1000L
                        val rttMs = ((nowUs - sentUs).coerceAtLeast(0L)) / 1000f
                        val (bat, temp) = readBatteryTelemetry()
                        _telemetry.value = _telemetry.value.copy(
                            transportRttMs = rttMs,
                            batteryPercent = bat,
                            temperatureC = temp
                        )
                        sendTelemetryReport(rttMs, bat, temp)
                    }
                }

                MessageType.CONTROL_COMMAND -> {
                    val obj = JSONObject(frame.payloadAsUtf8())
                    if (obj.optString("command").equals("monitors_sync", ignoreCase = true)) {
                        val payload = obj.optJSONObject("payload")
                        if (payload != null) {
                            _displayMode.value = payload.optString("mode", _displayMode.value)
                            _activeMonitorIndex.value = payload.optString("activeIndex", "0").toIntOrNull() ?: 0
                            val vddText = payload.optString("vddStatus", "")
                            if (vddText.isNotBlank()) {
                                _telemetry.value = _telemetry.value.copy(virtualDisplayStatus = vddText)
                            }
                            val monJson = payload.optString("monitorsJson", "")
                            if (monJson.isNotBlank()) {
                                runCatching { parseMonitorsArray(org.json.JSONArray(monJson)) }
                            }
                        }
                    }
                }

                else -> Unit
            }
        }
    }

    private fun startHeartbeatLoop() {
        heartbeatJob?.cancel()
        heartbeatJob = scope.launch {
            while (isActive && _state.value == ConnectionState.CONNECTED) {
                val nowUs = System.currentTimeMillis() * 1000L
                val buf = ByteBuffer.allocate(8).order(ByteOrder.LITTLE_ENDIAN).putLong(nowUs).array()
                sendFrame(ProtocolFrame(MessageType.HEARTBEAT_PING, 1, buf))
                delay(1500)
            }
        }
    }

    private fun sendTelemetryReport(rttMs: Float, batteryPct: Int, tempC: Float) {
        val tel = _telemetry.value
        val json = JSONObject().apply {
            put("captureMs", 0.0)
            put("encodeMs", 0.0)
            put("decodeMs", tel.decodeMs.toDouble())
            put("transportRttMs", rttMs.toDouble())
            put("currentFps", tel.fps.toDouble())
            put("droppedFrames", 0)
            put("bitrateKbps", 0.0)
            put("batteryPercent", batteryPct)
            put("temperatureC", tempC.toDouble())
        }.toString()
        sendFrame(ProtocolFrame.fromJson(MessageType.TELEMETRY_REPORT, json, 1))
    }

    private fun readBatteryTelemetry(): Pair<Int, Float> {
        val intent = context.registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED))
        val level = intent?.getIntExtra(BatteryManager.EXTRA_LEVEL, 100) ?: 100
        val scale = intent?.getIntExtra(BatteryManager.EXTRA_SCALE, 100) ?: 100
        val tempTenths = intent?.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, 0) ?: 0
        val pct = if (scale > 0) (level * 100) / scale else 100
        return pct to (tempTenths / 10f)
    }

    fun sendDisplayConfig(settings: ClientSettings, monitorIndex: Int = _activeMonitorIndex.value, mode: String = _displayMode.value) {
        _activeMonitorIndex.value = monitorIndex
        _displayMode.value = mode
        val json = JSONObject().apply {
            put("mode", mode)
            put("monitorIndex", monitorIndex)
            put("targetWidth", if (settings.targetFps >= 90) 1280 else 1920)
            put("targetHeight", if (settings.targetFps >= 90) 720 else 1080)
            put("targetFps", settings.targetFps)
            put("quality", settings.quality)
            put("codec", "jpeg")
            put("orientationDegrees", 0)
        }.toString()
        scope.launch { sendFrame(ProtocolFrame.fromJson(MessageType.DISPLAY_CONFIG, json, 1)) }
    }

    fun enableSecondMonitor(settings: ClientSettings) {
        _displayMode.value = "extended"
        sendControlCommand("enable_second_monitor")
        val targetIdx = _monitors.value.firstOrNull { it.isVirtual }?.index
            ?: _monitors.value.firstOrNull { !it.isPrimary }?.index
            ?: 1
        sendDisplayConfig(settings, monitorIndex = targetIdx, mode = "extended")
    }

    fun enableMirrorMode(settings: ClientSettings) {
        _displayMode.value = "mirror"
        _activeMonitorIndex.value = 0
        sendControlCommand("enable_mirror_mode")
        sendDisplayConfig(settings, monitorIndex = 0, mode = "mirror")
    }

    fun moveActiveWindowToSecondMonitor() {
        sendControlCommand("move_window_second_monitor")
    }

    fun centerCursorOnActiveMonitor() {
        sendControlCommand("center_cursor_active_monitor")
    }

    private fun parseMonitorsArray(arr: org.json.JSONArray?) {
        if (arr == null) return
        val list = mutableListOf<RemoteMonitor>()
        for (i in 0 until arr.length()) {
            val m = arr.optJSONObject(i) ?: continue
            list.add(
                RemoteMonitor(
                    index = m.optInt("index", i),
                    name = m.optString("name", "Display ${i + 1}"),
                    width = m.optInt("width", 1920),
                    height = m.optInt("height", 1080),
                    refreshRateHz = m.optInt("refreshRateHz", 60),
                    isPrimary = m.optBoolean("isPrimary", i == 0),
                    isVirtual = m.optBoolean("isVirtual", false)
                )
            )
        }
        if (list.isNotEmpty()) _monitors.value = list
    }

    fun sendPointer(packet: PointerEventPacket) {
        if (_state.value != ConnectionState.CONNECTED) return
        scope.launch { sendFrame(ProtocolFrame(MessageType.POINTER_EVENT, 1, packet.toBytes())) }
    }

    fun sendStylus(packet: StylusEventPacket) {
        if (_state.value != ConnectionState.CONNECTED) return
        scope.launch { sendFrame(ProtocolFrame(MessageType.STYLUS_EVENT, 1, packet.toBytes())) }
    }

    fun sendText(text: String) {
        if (_state.value != ConnectionState.CONNECTED || text.isEmpty()) return
        val json = JSONObject().apply {
            put("action", "text")
            put("virtualKey", 0)
            put("modifiers", org.json.JSONArray())
            put("text", text)
        }.toString()
        scope.launch { sendFrame(ProtocolFrame.fromJson(MessageType.KEY_EVENT, json, 1)) }
    }

    fun sendShortcut(shortcut: String) {
        if (_state.value != ConnectionState.CONNECTED || shortcut.isBlank()) return
        sendControlCommand("shortcut", mapOf("keys" to shortcut))
    }

    fun sendControlCommand(command: String, payload: Map<String, String> = emptyMap()) {
        if (_state.value != ConnectionState.CONNECTED) return
        val payloadObj = JSONObject()
        payload.forEach { (k, v) -> payloadObj.put(k, v) }
        val json = JSONObject().apply {
            put("command", command)
            put("payload", payloadObj)
        }.toString()
        scope.launch { sendFrame(ProtocolFrame.fromJson(MessageType.CONTROL_COMMAND, json, 1)) }
    }

    suspend fun discoverLanHosts(): List<DiscoveredHost> = withContext(Dispatchers.IO) {
        val found = mutableMapOf<String, DiscoveredHost>()
        runCatching {
            DatagramSocket().use { udp ->
                udp.broadcast = true
                udp.soTimeout = 1200
                val probe = ProtocolConstants.DISCOVERY_MAGIC.toByteArray(Charsets.UTF_8)
                val packet = DatagramPacket(
                    probe,
                    probe.size,
                    InetAddress.getByName("255.255.255.255"),
                    ProtocolConstants.DEFAULT_UDP_DISCOVERY_PORT
                )
                udp.send(packet)

                val buf = ByteArray(1024)
                val endAt = System.currentTimeMillis() + 1400
                while (System.currentTimeMillis() < endAt) {
                    val reply = DatagramPacket(buf, buf.size)
                    runCatching { udp.receive(reply) }.onSuccess {
                        val text = String(reply.data, 0, reply.length, Charsets.UTF_8)
                        if (text.startsWith("NEXTPAD_HOST_V1|")) {
                            val obj = JSONObject(text.removePrefix("NEXTPAD_HOST_V1|"))
                            val ip = reply.address.hostAddress ?: return@onSuccess
                            found[ip] = DiscoveredHost(
                                hostName = obj.optString("hostName", ip),
                                ipAddress = ip,
                                port = obj.optInt("port", ProtocolConstants.DEFAULT_TCP_PORT),
                                version = obj.optString("version", "1.0.0")
                            )
                        }
                    }
                }
            }
        }
        val list = found.values.toList()
        _discoveredHosts.value = list
        list
    }

    private fun sendFrame(frame: ProtocolFrame) {
        val out = outputStream ?: return
        synchronized(sendLock) {
            runCatching { ProtocolFrame.write(out, frame) }
        }
    }
}
