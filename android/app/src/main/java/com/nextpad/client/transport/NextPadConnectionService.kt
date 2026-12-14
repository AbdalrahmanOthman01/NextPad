package com.nextpad.client.transport

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.IBinder
import androidx.core.app.NotificationCompat
import com.nextpad.client.MainActivity
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch

/**
 * Process-scoped holder keeping the active NextPadClient alive when MainActivity
 * is backgrounded or swiped away while Background Mode is enabled.
 */
object NextPadSessionHolder {
    @Volatile
    private var instance: NextPadClient? = null

    @Volatile
    private var tokenCallback: ((String) -> Unit)? = null

    fun getOrCreate(context: Context, onTokenIssued: (String) -> Unit): NextPadClient {
        tokenCallback = onTokenIssued
        return instance ?: synchronized(this) {
            instance ?: NextPadClient(context.applicationContext) { token ->
                tokenCallback?.invoke(token)
            }.also { instance = it }
        }
    }

    fun getExisting(): NextPadClient? = instance
}

class NextPadConnectionService : Service() {

    private val serviceScope = CoroutineScope(SupervisorJob() + Dispatchers.Default)
    private var observerJob: Job? = null

    override fun onCreate() {
        super.onCreate()
        ensureChannel()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == ACTION_STOP) {
            NextPadSessionHolder.getExisting()?.disconnect()
            stopForeground(STOP_FOREGROUND_REMOVE)
            stopSelf()
            return START_NOT_STICKY
        }

        val initialNotif = buildNotification("NEXTPAD Background Service", "Keeping connection active in background")
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            startForeground(NOTIFICATION_ID, initialNotif, ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC)
        } else {
            startForeground(NOTIFICATION_ID, initialNotif)
        }

        observeSessionState()
        return START_STICKY
    }

    private fun observeSessionState() {
        observerJob?.cancel()
        val client = NextPadSessionHolder.getExisting() ?: return
        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager

        observerJob = serviceScope.launch {
            combine(client.state, client.telemetry) { state, tel -> state to tel }
                .collect { (state, tel) ->
                    val (title, text) = when (state) {
                        ConnectionState.CONNECTED -> "NEXTPAD Connected" to "${tel.hostName.ifBlank { "Windows Host" }} • ${"%.0f".format(tel.fps)} FPS • ${"%.0f".format(tel.transportRttMs)} ms"
                        ConnectionState.CONNECTING -> "NEXTPAD Connecting..." to "Reconnecting to Windows Host in background"
                        ConnectionState.PAIRING_REQUIRED -> "NEXTPAD Pairing Required" to "Tap to enter the 6-digit PIN"
                        ConnectionState.DISCONNECTED -> "NEXTPAD Standby" to "Ready in background — tap to open"
                    }
                    nm.notify(NOTIFICATION_ID, buildNotification(title, text))
                }
        }
    }

    private fun ensureChannel() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val channel = NotificationChannel(
                CHANNEL_ID,
                "NEXTPAD Background Connection",
                NotificationManager.IMPORTANCE_LOW
            ).apply {
                description = "Keeps NEXTPAD USB/Wi-Fi connection alive while minimized or switched away"
                setShowBadge(false)
            }
            val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
            nm.createNotificationChannel(channel)
        }
    }

    private fun buildNotification(title: String, text: String): Notification {
        val openIntent = Intent(this, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP
        }
        val openPending = PendingIntent.getActivity(
            this,
            0,
            openIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val stopIntent = Intent(this, NextPadConnectionService::class.java).apply {
            action = ACTION_STOP
        }
        val stopPending = PendingIntent.getService(
            this,
            1,
            stopIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        return NotificationCompat.Builder(this, CHANNEL_ID)
            .setSmallIcon(android.R.drawable.stat_sys_data_bluetooth)
            .setContentTitle(title)
            .setContentText(text)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setContentIntent(openPending)
            .addAction(0, "Disconnect", stopPending)
            .build()
    }

    override fun onDestroy() {
        observerJob?.cancel()
        serviceScope.cancel()
        super.onDestroy()
    }

    override fun onBind(intent: Intent?): IBinder? = null

    companion object {
        private const val CHANNEL_ID = "nextpad_connection_channel"
        private const val NOTIFICATION_ID = 4762
        const val ACTION_START = "com.nextpad.client.ACTION_START_BG"
        const val ACTION_STOP = "com.nextpad.client.ACTION_STOP_BG"

        fun start(context: Context) {
            val intent = Intent(context.applicationContext, NextPadConnectionService::class.java).apply {
                action = ACTION_START
            }
            runCatching {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                    context.applicationContext.startForegroundService(intent)
                } else {
                    context.applicationContext.startService(intent)
                }
            }
        }

        fun stop(context: Context) {
            val intent = Intent(context.applicationContext, NextPadConnectionService::class.java).apply {
                action = ACTION_STOP
            }
            runCatching { context.applicationContext.stopService(intent) }
        }
    }
}
