package com.nextpad.client.transport

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.BroadcastReceiver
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
 * is minimized/backgrounded while Background Mode is enabled, and coordinating
 * clean shutdown when the user explicitly closes the app.
 */
object NextPadSessionHolder {
    @Volatile
    private var instance: NextPadClient? = null

    @Volatile
    private var tokenCallback: ((String) -> Unit)? = null

    @Volatile
    private var exitCallback: (() -> Unit)? = null

    fun getOrCreate(context: Context, onTokenIssued: (String) -> Unit): NextPadClient {
        tokenCallback = onTokenIssued
        return instance ?: synchronized(this) {
            instance ?: NextPadClient(context.applicationContext) { token ->
                tokenCallback?.invoke(token)
            }.also { instance = it }
        }
    }

    fun getExisting(): NextPadClient? = instance

    fun registerExitCallback(cb: (() -> Unit)?) {
        exitCallback = cb
    }

    fun triggerExitActivity() {
        runCatching { exitCallback?.invoke() }
    }
}

/**
 * Reliable BroadcastReceiver for the notification's "Disconnect & Close" action.
 * Using PendingIntent.getBroadcast avoids Android 12+ BackgroundServiceStartNotAllowedException
 * that silently drops PendingIntent.getService calls from background notifications.
 */
class NextPadServiceActionReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent?) {
        if (intent?.action == NextPadConnectionService.ACTION_STOP) {
            NextPadSessionHolder.getExisting()?.disconnect()
            NextPadConnectionService.stop(context)
            NextPadSessionHolder.triggerExitActivity()
        }
    }
}

class NextPadConnectionService : Service() {

    private val serviceScope = CoroutineScope(SupervisorJob() + Dispatchers.Default)
    private var observerJob: Job? = null
    @Volatile
    private var stopping = false

    override fun onCreate() {
        super.onCreate()
        ensureChannel()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent == null || intent.action == ACTION_STOP) {
            shutdownServiceCompletely()
            return START_NOT_STICKY
        }

        stopping = false
        val initialNotif = buildNotification("NEXTPAD Connected", "Running in background — tap Close to exit")
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            startForeground(NOTIFICATION_ID, initialNotif, ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC)
        } else {
            startForeground(NOTIFICATION_ID, initialNotif)
        }

        observeSessionState()
        // START_NOT_STICKY prevents Android from zombie-restarting the service after the user closes the app.
        return START_NOT_STICKY
    }

    /**
     * Called by Android ONLY when the user explicitly swipes NEXTPAD away from Recent Apps.
     * Pressing Home or switching apps does NOT invoke this, so background streaming stays alive
     * when minimized, while swiping the app away closes everything cleanly.
     */
    override fun onTaskRemoved(rootIntent: Intent?) {
        shutdownServiceCompletely()
        super.onTaskRemoved(rootIntent)
    }

    private fun shutdownServiceCompletely() {
        if (stopping) return
        stopping = true
        observerJob?.cancel()
        observerJob = null
        NextPadSessionHolder.getExisting()?.disconnect()
        removeNotificationAndForeground()
        stopSelf()
    }

    private fun removeNotificationAndForeground() {
        runCatching {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.N) {
                stopForeground(STOP_FOREGROUND_REMOVE)
            } else {
                @Suppress("DEPRECATION")
                stopForeground(true)
            }
        }
        runCatching {
            val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
            nm.cancel(NOTIFICATION_ID)
        }
    }

    private fun observeSessionState() {
        observerJob?.cancel()
        val client = NextPadSessionHolder.getExisting() ?: return
        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        var sawActiveState = false

        observerJob = serviceScope.launch {
            combine(client.state, client.telemetry) { state, tel -> state to tel }
                .collect { (state, tel) ->
                    if (stopping) return@collect
                    if (state != ConnectionState.DISCONNECTED) {
                        sawActiveState = true
                    } else if (sawActiveState) {
                        // Session disconnected cleanly — stop foreground service so no stuck notification remains.
                        shutdownServiceCompletely()
                        return@collect
                    }

                    val (title, text) = when (state) {
                        ConnectionState.CONNECTED -> "NEXTPAD Connected" to "${tel.hostName.ifBlank { "Windows Host" }} • ${"%.0f".format(tel.fps)} FPS • ${"%.0f".format(tel.transportRttMs)} ms"
                        ConnectionState.CONNECTING -> "NEXTPAD Connecting..." to "Connecting to Windows Host in background"
                        ConnectionState.PAIRING_REQUIRED -> "NEXTPAD Pairing Required" to "Tap to enter the 6-digit PIN"
                        ConnectionState.DISCONNECTED -> "NEXTPAD Starting..." to "Preparing connection"
                    }
                    if (!stopping) {
                        nm.notify(NOTIFICATION_ID, buildNotification(title, text))
                    }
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

        val stopIntent = Intent(this, NextPadServiceActionReceiver::class.java).apply {
            action = ACTION_STOP
        }
        val stopPending = PendingIntent.getBroadcast(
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
            .addAction(0, "Disconnect & Close", stopPending)
            .build()
    }

    override fun onDestroy() {
        stopping = true
        observerJob?.cancel()
        observerJob = null
        serviceScope.cancel()
        removeNotificationAndForeground()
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
            val appCtx = context.applicationContext
            runCatching {
                val nm = appCtx.getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
                nm.cancel(NOTIFICATION_ID)
            }
            runCatching {
                appCtx.stopService(Intent(appCtx, NextPadConnectionService::class.java))
            }
        }
    }
}
