package com.musicplayer.app.playback

import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.media.AudioManager
import android.media.audiofx.Equalizer
import android.os.Handler
import android.os.Looper
import androidx.media3.common.AudioAttributes
import androidx.media3.common.C
import androidx.media3.common.MediaItem
import androidx.media3.common.Player
import androidx.media3.common.TrackSelectionParameters.AudioOffloadPreferences
import androidx.media3.common.util.UnstableApi
import androidx.media3.exoplayer.DefaultRenderersFactory
import androidx.media3.exoplayer.ExoPlayer
import androidx.media3.exoplayer.audio.AudioSink
import androidx.media3.exoplayer.audio.DefaultAudioSink
import androidx.media3.session.MediaSession
import androidx.media3.session.MediaSession.MediaItemsWithStartPosition
import androidx.media3.session.MediaSessionService
import com.google.common.util.concurrent.Futures
import com.google.common.util.concurrent.ListenableFuture
import com.musicplayer.app.MainActivity
import com.musicplayer.app.data.MusicRepository
import com.musicplayer.app.data.PlaybackStateStore
import kotlin.math.roundToInt

/**
 * Serviço que toca a música. Fica separado da tela: continua com a tela desligada ou com outro app
 * aberto, e mostra os controles na notificação, na tela de bloqueio e no fone Bluetooth.
 */
@androidx.annotation.OptIn(UnstableApi::class)
class PlaybackService : MediaSessionService() {

    private var session: MediaSession? = null
    private val handler = Handler(Looper.getMainLooper())

    override fun onCreate() {
        super.onCreate()
        EqSettings.init(this)

        // O equalizador entra na cadeia de áudio do ExoPlayer (depois de decodificar, antes do alto-falante).
        val renderers = object : DefaultRenderersFactory(this) {
            override fun buildAudioSink(
                context: Context,
                enableFloatOutput: Boolean,
                enableAudioTrackPlaybackParams: Boolean,
            ): AudioSink = DefaultAudioSink.Builder(context)
                .setAudioProcessors(arrayOf(EqualizerAudioProcessor()))
                .setEnableAudioTrackPlaybackParams(enableAudioTrackPlaybackParams)
                .build()
        }

        val player = ExoPlayer.Builder(this, renderers)
            // Foco de áudio: pausa numa ligação e volta depois; abaixa durante avisos do GPS etc.
            .setAudioAttributes(
                AudioAttributes.Builder()
                    .setUsage(C.USAGE_MEDIA)
                    .setContentType(C.AUDIO_CONTENT_TYPE_MUSIC)
                    .build(),
                /* handleAudioFocus = */ true,
            )
            // Pausa quando o fone é desconectado (com fio ou Bluetooth).
            .setHandleAudioBecomingNoisy(true)
            // Mantém o processador acordado só enquanto toca (tela desligada).
            .setWakeMode(C.WAKE_MODE_LOCAL)
            .build()

        // Sessão de áudio fixa: o equalizador do chip se prende a ela (e não muda a cada música).
        val audioManager = getSystemService(AUDIO_SERVICE) as AudioManager
        player.audioSessionId = audioManager.generateAudioSessionId()

        applyEq(player, EqSettings.state.value)
        // Mexeu no equalizador: aplica na hora (no chip ou no filtro do app).
        eqListener = { state -> applyEq(player, state) }
        EqSettings.addListener(eqListener)

        player.addListener(object : Player.Listener {
            override fun onMediaItemTransition(mediaItem: MediaItem?, reason: Int) = save()
            override fun onIsPlayingChanged(isPlaying: Boolean) {
                save()
                handler.removeCallbacks(periodicSave)
                if (isPlaying) handler.postDelayed(periodicSave, SAVE_INTERVAL_MS)
            }
            override fun onShuffleModeEnabledChanged(shuffleModeEnabled: Boolean) = save()
            override fun onRepeatModeChanged(repeatMode: Int) = save()
        })

        val openApp = PendingIntent.getActivity(
            this, 0,
            Intent(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
        )
        session = MediaSession.Builder(this, player)
            .setSessionActivity(openApp)
            .setCallback(SessionCallback())
            .build()
    }

    override fun onGetSession(controllerInfo: MediaSession.ControllerInfo): MediaSession? = session

    private var eqListener: (EqState) -> Unit = {}
    private var offloadOn: Boolean? = null
    private var chipEq: Equalizer? = null

    /**
     * Dois modos de equalizar:
     * - Econômico (padrão): o som continua no chip (offload) e quem equaliza é o equalizador do próprio
     *   chip (Qualcomm "offload_bundle"); a curva das 10 barras é convertida para os pontos dele.
     * - Preciso: o filtro do app, igual ao do PC; exige tirar o som do chip (gasta mais bateria).
     */
    private fun applyEq(player: ExoPlayer, s: EqState) {
        if (s.isActive && !s.precise) applyChipEq(player, s) else chipEq?.enabled = false
        applyOffload(player, wantOffload = !EqSettings.useAppFilter(s))
    }

    private fun applyChipEq(player: ExoPlayer, s: EqState) {
        val eq = chipEq ?: runCatching { Equalizer(0, player.audioSessionId) }.getOrNull()?.also { chipEq = it }
        if (eq == null) {
            EqSettings.chipEqAvailable = false // sem equalizador no chip: o filtro do app assume
            return
        }
        runCatching {
            val range = eq.bandLevelRange // em milibéis
            EqSettings.chipBands = eq.numberOfBands.toInt()
            for (b in 0 until eq.numberOfBands) {
                val centerHz = eq.getCenterFreq(b.toShort()) / 1000f
                val mb = (EqDsp.responseDb(s.gains, centerHz) * 100).roundToInt()
                eq.setBandLevel(b.toShort(), mb.coerceIn(range[0].toInt(), range[1].toInt()).toShort())
            }
            eq.enabled = true
        }.onFailure { EqSettings.chipEqAvailable = false }
    }

    /**
     * "Audio offload": quando o celular suporta, o chip de som decodifica o MP3 sozinho e o processador
     * quase dorme com a tela desligada — o modo que menos gasta bateria. Só é desligado quando o filtro
     * do próprio app precisa receber o som (modo preciso).
     */
    private fun applyOffload(player: Player, wantOffload: Boolean) {
        if (offloadOn == wantOffload) return
        offloadOn = wantOffload
        player.trackSelectionParameters = player.trackSelectionParameters.buildUpon()
            .setAudioOffloadPreferences(
                AudioOffloadPreferences.Builder()
                    .setAudioOffloadMode(
                        if (wantOffload) AudioOffloadPreferences.AUDIO_OFFLOAD_MODE_ENABLED
                        else AudioOffloadPreferences.AUDIO_OFFLOAD_MODE_DISABLED,
                    )
                    .setIsGaplessSupportRequired(false)
                    .build(),
            )
            .build()
    }

    /** App removido da lista de recentes: se não está tocando, encerra o serviço. */
    override fun onTaskRemoved(rootIntent: Intent?) {
        val player = session?.player
        if (player == null || !player.playWhenReady || player.mediaItemCount == 0) {
            save()
            stopSelf()
        }
    }

    override fun onDestroy() {
        handler.removeCallbacksAndMessages(null)
        EqSettings.removeListener(eqListener)
        chipEq?.release()
        chipEq = null
        session?.run {
            PlaybackStateStore.save(this@PlaybackService, player)
            player.release()
            release()
        }
        session = null
        super.onDestroy()
    }

    private fun save() {
        session?.player?.let { PlaybackStateStore.save(this, it) }
    }

    /** Salva a posição de tempos em tempos, caso o sistema feche o app tocando. */
    private val periodicSave = object : Runnable {
        override fun run() {
            save()
            handler.postDelayed(this, SAVE_INTERVAL_MS)
        }
    }

    private inner class SessionCallback : MediaSession.Callback {
        /** As músicas chegam da tela só com o ID; aqui vira o endereço do arquivo no celular. */
        override fun onAddMediaItems(
            mediaSession: MediaSession,
            controller: MediaSession.ControllerInfo,
            mediaItems: MutableList<MediaItem>,
        ): ListenableFuture<MutableList<MediaItem>> =
            Futures.immediateFuture(mediaItems.map { MusicRepository.withUri(it) }.toMutableList())

        /**
         * "Play" no fone Bluetooth ou na tela de bloqueio com o app fechado:
         * volta a fila e a música de onde parou.
         */
        override fun onPlaybackResumption(
            mediaSession: MediaSession,
            controller: MediaSession.ControllerInfo,
        ): ListenableFuture<MediaItemsWithStartPosition> {
            val saved = PlaybackStateStore.load(this@PlaybackService)
                ?: return Futures.immediateFailedFuture(UnsupportedOperationException("nada salvo"))
            val songs = MusicRepository.songsByIds(this@PlaybackService, saved.ids)
            val items = saved.ids.mapNotNull { songs[it]?.toMediaItem() }
            if (items.isEmpty()) return Futures.immediateFailedFuture(UnsupportedOperationException("músicas não existem mais"))
            val index = items.indexOfFirst { it.mediaId == saved.currentId.toString() }.coerceAtLeast(0)
            return Futures.immediateFuture(MediaItemsWithStartPosition(items, index, saved.positionMs))
        }
    }

    private companion object {
        const val SAVE_INTERVAL_MS = 15_000L
    }
}
