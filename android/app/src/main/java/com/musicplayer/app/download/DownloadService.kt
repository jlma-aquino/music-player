package com.musicplayer.app.download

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
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import com.musicplayer.app.MainActivity
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch

/**
 * Mantém o app vivo enquanto há downloads (inclusive com a tela desligada) e mostra o progresso
 * numa notificação. Para sozinho quando a fila termina.
 */
class DownloadService : Service() {

    companion object {
        private const val CHANNEL = "downloads"
        private const val NOTIFICATION_ID = 42

        fun start(context: Context) {
            ContextCompat.startForegroundService(context, Intent(context, DownloadService::class.java))
        }
    }

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    private var started = false

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        Downloader.init(this)
        createChannel()
        ServiceCompat.startForeground(
            this, NOTIFICATION_ID, build("Preparando downloads…", 0, 0),
            if (Build.VERSION.SDK_INT >= 29) ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC else 0,
        )
        if (!started) {
            started = true
            scope.launch {
                Downloader.jobs.collect { jobs ->
                    val pending = jobs.count { it.state == DlState.Queued || it.isActive }
                    if (pending == 0) {
                        val done = jobs.count { it.state == DlState.Done }
                        val failed = jobs.count { it.state == DlState.Failed }
                        finish(done, failed)
                        return@collect
                    }
                    val active = jobs.filter { it.isActive }
                    val total = jobs.count { it.state != DlState.Canceled }
                    val finished = jobs.count { it.state == DlState.Done || it.state == DlState.Failed }
                    val title = active.firstOrNull()?.title ?: "Na fila"
                    notify(build("Baixando ${finished + 1} de $total · $title", finished, total))
                }
            }
        }
        return START_NOT_STICKY
    }

    private fun finish(done: Int, failed: Int) {
        ServiceCompat.stopForeground(this, ServiceCompat.STOP_FOREGROUND_REMOVE)
        if (done + failed > 0) {
            val text = buildString {
                append(if (done == 1) "1 música baixada" else "$done músicas baixadas")
                if (failed > 0) append(" · $failed com erro")
            }
            notify(build(text, 0, 0, ongoing = false), id = NOTIFICATION_ID + 1)
        }
        stopSelf()
        started = false
        scope.coroutineContext[kotlinx.coroutines.Job]?.children?.forEach { it.cancel() }
    }

    override fun onDestroy() {
        scope.cancel()
        super.onDestroy()
    }

    private fun build(text: String, done: Int, total: Int, ongoing: Boolean = true): Notification {
        val open = PendingIntent.getActivity(
            this, 1,
            Intent(this, MainActivity::class.java).putExtra(MainActivity.EXTRA_OPEN_DOWNLOADS, true)
                .addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
        )
        return NotificationCompat.Builder(this, CHANNEL)
            .setSmallIcon(if (ongoing) android.R.drawable.stat_sys_download else android.R.drawable.stat_sys_download_done)
            .setContentTitle("Music Player")
            .setContentText(text)
            .setOnlyAlertOnce(true)
            .setOngoing(ongoing)
            .setAutoCancel(!ongoing)
            .setContentIntent(open)
            .apply { if (ongoing && total > 0) setProgress(total, done, false) }
            .build()
    }

    private fun notify(n: Notification, id: Int = NOTIFICATION_ID) {
        getSystemService(NotificationManager::class.java).notify(id, n)
    }

    private fun createChannel() {
        if (Build.VERSION.SDK_INT >= 26) {
            getSystemService(NotificationManager::class.java).createNotificationChannel(
                NotificationChannel(CHANNEL, "Downloads", NotificationManager.IMPORTANCE_LOW),
            )
        }
    }
}
