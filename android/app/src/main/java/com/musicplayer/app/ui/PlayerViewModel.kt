package com.musicplayer.app.ui

import android.app.Application
import android.content.ComponentName
import android.database.ContentObserver
import android.graphics.Bitmap
import android.os.Handler
import android.os.Looper
import android.provider.MediaStore
import androidx.compose.ui.graphics.Color
import androidx.core.content.ContextCompat
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import androidx.media3.common.C
import androidx.media3.common.Player
import androidx.media3.session.MediaController
import androidx.media3.session.SessionToken
import com.google.common.util.concurrent.ListenableFuture
import com.musicplayer.app.data.Artwork
import com.musicplayer.app.data.MusicFolders
import com.musicplayer.app.data.MusicRepository
import com.musicplayer.app.data.PlaybackStateStore
import com.musicplayer.app.data.Playlist
import com.musicplayer.app.data.PlaylistStore
import com.musicplayer.app.data.Song
import com.musicplayer.app.download.DownloadJob
import com.musicplayer.app.download.DownloadTarget
import com.musicplayer.app.download.Downloader
import com.musicplayer.app.playback.EqSettings
import com.musicplayer.app.playback.EqState
import com.musicplayer.app.playback.PlaybackService
import com.musicplayer.app.update.UpdateState
import com.musicplayer.app.update.Updater
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/** O que a tela precisa saber do player. */
data class PlayerUi(
    val current: Song? = null,
    val isPlaying: Boolean = false,
    val durationMs: Long = 0,
    val shuffle: Boolean = false,
    val repeatMode: Int = Player.REPEAT_MODE_OFF,
) {
    val hasMedia get() = current != null
}

/** Uma música na fila "A seguir": [index] é a posição real na fila do player. */
data class QueueEntry(val index: Int, val song: Song, val isCurrent: Boolean)

/**
 * Liga as telas ao serviço de música (PlaybackService) por um MediaController.
 * A música em si mora no serviço: fechar a tela não para o som.
 */
class PlayerViewModel(app: Application) : AndroidViewModel(app) {

    private val _songs = MutableStateFlow<List<Song>>(emptyList())
    val songs: StateFlow<List<Song>> = _songs.asStateFlow()
    private var songsById: Map<Long, Song> = emptyMap()

    val query = MutableStateFlow("")

    /** Lista da tela, já filtrada pela pesquisa (título, artista ou álbum; várias palavras). */
    val visibleSongs: StateFlow<List<Song>> = combine(_songs, query) { list, q ->
        val terms = q.trim().lowercase().split(' ').filter { it.isNotEmpty() }
        if (terms.isEmpty()) list
        else list.filter { s ->
            val text = "${s.title} ${s.artist} ${s.album}".lowercase()
            terms.all { it in text }
        }
    }.stateIn(viewModelScope, SharingStarted.Eagerly, emptyList())

    private val _hasPermission = MutableStateFlow(false)
    val hasPermission: StateFlow<Boolean> = _hasPermission.asStateFlow()

    private val _ui = MutableStateFlow(PlayerUi())
    val ui: StateFlow<PlayerUi> = _ui.asStateFlow()

    private val _positionMs = MutableStateFlow(0L)
    val positionMs: StateFlow<Long> = _positionMs.asStateFlow()

    private val _cover = MutableStateFlow<Bitmap?>(null)
    val cover: StateFlow<Bitmap?> = _cover.asStateFlow()

    private val _coverColor = MutableStateFlow(Artwork.DefaultBackground)
    val coverColor: StateFlow<Color> = _coverColor.asStateFlow()

    private val playlistStore = PlaylistStore.get(app)
    val playlists: StateFlow<List<Playlist>> = playlistStore.playlists

    /** Fila "A seguir", na ordem em que vai tocar (respeita o aleatório). */
    private val _queue = MutableStateFlow<List<QueueEntry>>(emptyList())
    val queue: StateFlow<List<QueueEntry>> = _queue.asStateFlow()

    /** Avisos curtos na parte de baixo da tela ("Vai tocar em seguida" etc.). */
    private val _messages = MutableSharedFlow<String>(extraBufferCapacity = 4)
    val messages: SharedFlow<String> = _messages

    private fun message(text: String) {
        _messages.tryEmit(text)
    }

    private var controllerFuture: ListenableFuture<MediaController>? = null
    private var controller: MediaController? = null
    private var coverJob: Job? = null
    private var restoreDone = false

    private val playerListener = object : Player.Listener {
        override fun onEvents(player: Player, events: Player.Events) = refresh()
    }

    // Músicas novas ou apagadas no celular: atualiza a lista sozinha (com uma pequena espera).
    private val mediaObserver = object : ContentObserver(Handler(Looper.getMainLooper())) {
        private val reload = Runnable { loadLibrary() }
        override fun onChange(selfChange: Boolean) {
            val h = Handler(Looper.getMainLooper())
            h.removeCallbacks(reload)
            h.postDelayed(reload, 1500)
        }
    }

    // ---------- Downloads ----------

    val downloads: StateFlow<List<DownloadJob>> = Downloader.jobs
    val downloadToolStatus: StateFlow<String> = Downloader.toolStatus
    val downloadLink = MutableStateFlow("")
    val downloadTarget = MutableStateFlow<DownloadTarget>(DownloadTarget.NewFromLink)
    private val _readingLink = MutableStateFlow(false)
    val readingLink: StateFlow<Boolean> = _readingLink.asStateFlow()

    /** Link recebido pelo "Compartilhar" de outro app: a tela abre a aba Downloads com ele. */
    val openDownloads = MutableStateFlow(false)

    fun receiveSharedText(text: String) {
        val url = Regex("""https?://\S+""").find(text)?.value ?: return message("Não achei um link no que foi compartilhado")
        downloadLink.value = url
        openDownloads.value = true
    }

    fun startDownload() {
        val link = downloadLink.value.trim()
        if (link.isEmpty() || _readingLink.value) return
        _readingLink.value = true
        viewModelScope.launch {
            val result = runCatching { withContext(Dispatchers.IO) { Downloader.addLink(link, downloadTarget.value) } }
            _readingLink.value = false
            result.onSuccess { downloadLink.value = ""; message(it) }
                .onFailure { message("Não deu para ler o link: ${it.message}") }
        }
    }

    fun cancelDownload(id: String) = Downloader.cancel(id)
    fun retryDownload(id: String) = Downloader.retry(id)
    fun clearFinishedDownloads() = Downloader.clearFinished()
    fun cancelAllDownloads() = Downloader.cancelAll()
    fun updateYtDlp() = Downloader.updateNow { message(it) }

    // ---------- Atualização do app ----------

    val update: StateFlow<UpdateState> = Updater.state
    val appVersion: String get() = Updater.currentVersion

    /** Procura sozinho ao abrir (no máximo a cada 12 h); a versão "ignorada" não volta a avisar. */
    private fun autoCheckUpdate() {
        viewModelScope.launch {
            Updater.check(getApplication(), manual = false)
            val s = Updater.state.value
            if (s is UpdateState.Available && Updater.isDismissed(getApplication(), s.release.version)) _updatePrompt.value = false
        }
    }

    /** O aviso de versão nova está aberto? (fecha com "Depois", volta pelo botão em Downloads) */
    private val _updatePrompt = MutableStateFlow(true)
    val updatePrompt: StateFlow<Boolean> = _updatePrompt.asStateFlow()

    fun checkUpdateNow() {
        _updatePrompt.value = true
        viewModelScope.launch { Updater.check(getApplication(), manual = true)?.let(::message) }
    }

    fun startUpdate() {
        val s = Updater.state.value
        val app = getApplication<Application>()
        when (s) {
            is UpdateState.Available -> viewModelScope.launch { Updater.download(app, s.release) }
            is UpdateState.Ready -> if (!Updater.install(app)) message("Permita \"instalar apps\" para o Music Player e toque em Instalar de novo")
            else -> {}
        }
    }

    fun postponeUpdate() {
        val s = Updater.state.value
        if (s is UpdateState.Available) Updater.dismiss(getApplication(), s.release.version)
        Updater.clearFailure()
        _updatePrompt.value = false
    }

    // ---------- Equalizador ----------

    val eq: StateFlow<EqState> = EqSettings.state

    fun setEqEnabled(enabled: Boolean) = EqSettings.setEnabled(enabled)
    fun applyEqPreset(name: String) = EqSettings.applyPreset(name)
    fun setEqGain(band: Int, db: Float) = EqSettings.setGain(band, db)
    fun setEqPrecise(precise: Boolean) = EqSettings.setPrecise(precise)

    init {
        EqSettings.init(app)
        Downloader.init(app)
        Updater.cleanup(app)
        autoCheckUpdate()
        viewModelScope.launch {
            playlistStore.load()
            // Uma vez: as músicas que o app já tinha baixado vão para as pastas das playlists.
            withContext(Dispatchers.IO) { runCatching { MusicFolders.migrateOnce(getApplication(), playlistStore.playlists.value) } }
        }
        val app = getApplication<Application>()
        val token = SessionToken(app, ComponentName(app, PlaybackService::class.java))
        controllerFuture = MediaController.Builder(app, token).buildAsync().also { future ->
            future.addListener({
                val c = runCatching { future.get() }.getOrNull() ?: return@addListener
                // Primeiro guarda a conexão; só depois restaura (restoreIfEmpty/refresh usam `controller`).
                controller = c
                c.addListener(playerListener)
                restoreIfEmpty()
                refresh()
            }, ContextCompat.getMainExecutor(app))
        }
    }

    // ---------- Biblioteca ----------

    fun onPermissionResult(granted: Boolean) {
        _hasPermission.value = granted
        if (granted) {
            loadLibrary()
            runCatching {
                getApplication<Application>().contentResolver.registerContentObserver(
                    MediaStore.Audio.Media.EXTERNAL_CONTENT_URI, true, mediaObserver,
                )
            }
        }
    }

    private fun loadLibrary() {
        viewModelScope.launch {
            val list = withContext(Dispatchers.IO) { MusicRepository.loadSongs(getApplication()) }
            songsById = list.associateBy { it.id }
            _songs.value = list
            restoreIfEmpty()
            refresh()
        }
    }

    /** Ao abrir o app: volta a fila e a música de onde parou (pausado). */
    private fun restoreIfEmpty() {
        val c = controller ?: return
        if (restoreDone || c.mediaItemCount > 0 || songsById.isEmpty()) return
        restoreDone = true
        val saved = PlaybackStateStore.load(getApplication()) ?: return
        val items = saved.ids.mapNotNull { songsById[it]?.toMediaItem() }
        if (items.isEmpty()) return
        val index = items.indexOfFirst { it.mediaId == saved.currentId.toString() }.coerceAtLeast(0)
        c.setMediaItems(items, index, saved.positionMs)
        c.shuffleModeEnabled = saved.shuffle
        c.repeatMode = saved.repeatMode
        c.prepare()
    }

    // ---------- Controles ----------

    /** Toca a lista visível a partir da música escolhida (a fila vira essa lista). */
    fun playFrom(list: List<Song>, index: Int) {
        val c = controller ?: return
        c.setMediaItems(list.map { it.toMediaItem() }, index, 0)
        c.prepare()
        c.play()
    }

    fun togglePlay() {
        val c = controller ?: return
        if (c.isPlaying) c.pause() else {
            if (c.playbackState == Player.STATE_ENDED) c.seekTo(c.currentMediaItemIndex, 0)
            c.play()
        }
    }

    fun next() = controller?.seekToNext() ?: Unit

    /** Como no PC: depois de alguns segundos, "anterior" volta ao começo da música atual. */
    fun previous() = controller?.seekToPrevious() ?: Unit

    fun seekTo(positionMs: Long) {
        controller?.seekTo(positionMs)
        _positionMs.value = positionMs
    }

    fun toggleShuffle() {
        controller?.let { it.shuffleModeEnabled = !it.shuffleModeEnabled }
    }

    fun cycleRepeat() {
        controller?.let {
            it.repeatMode = when (it.repeatMode) {
                Player.REPEAT_MODE_OFF -> Player.REPEAT_MODE_ALL
                Player.REPEAT_MODE_ALL -> Player.REPEAT_MODE_ONE
                else -> Player.REPEAT_MODE_OFF
            }
        }
    }

    // ---------- Fila ----------

    private fun indexInQueue(songId: Long): Int {
        val c = controller ?: return -1
        return (0 until c.mediaItemCount).firstOrNull { c.getMediaItemAt(it).mediaId == songId.toString() } ?: -1
    }

    /** Coloca a música logo depois da atual (se já estiver na fila, só muda de lugar). */
    fun playNext(song: Song) {
        val c = controller ?: return
        if (c.mediaItemCount == 0) return playFrom(listOf(song), 0)
        val current = c.currentMediaItemIndex
        val existing = indexInQueue(song.id)
        when {
            existing == current -> return message("Essa música já está tocando")
            existing >= 0 -> c.moveMediaItem(existing, if (existing < current) current else current + 1)
            else -> c.addMediaItem(current + 1, song.toMediaItem())
        }
        message(if (c.shuffleModeEnabled) "Adicionada à fila (o aleatório está ligado)" else "\"${song.title}\" vai tocar em seguida")
    }

    fun addToQueue(song: Song) {
        val c = controller ?: return
        if (c.mediaItemCount == 0) return playFrom(listOf(song), 0)
        if (indexInQueue(song.id) >= 0) return message("Essa música já está na fila")
        c.addMediaItem(song.toMediaItem())
        message("Adicionada à fila")
    }

    fun playQueueItem(index: Int) {
        val c = controller ?: return
        c.seekTo(index, 0)
        c.play()
    }

    /** Reordenar a fila (só com o aleatório desligado: aí a ordem da tela é a ordem real). */
    fun moveQueueItem(from: Int, to: Int) {
        val c = controller ?: return
        if (c.shuffleModeEnabled || from == to) return
        c.moveMediaItem(from, to)
    }

    fun removeFromQueue(index: Int) {
        controller?.removeMediaItem(index)
    }

    private fun buildQueue(c: Player): List<QueueEntry> {
        val timeline = c.currentTimeline
        if (timeline.isEmpty) return emptyList()
        val out = ArrayList<QueueEntry>(c.mediaItemCount)
        var i = timeline.getFirstWindowIndex(c.shuffleModeEnabled)
        var guard = 0
        while (i != C.INDEX_UNSET && guard++ < c.mediaItemCount) {
            val song = c.getMediaItemAt(i).mediaId.toLongOrNull()?.let { songsById[it] }
            if (song != null) out += QueueEntry(i, song, i == c.currentMediaItemIndex)
            i = timeline.getNextWindowIndex(i, Player.REPEAT_MODE_OFF, c.shuffleModeEnabled)
        }
        return out
    }

    // ---------- Playlists ----------

    fun songsOf(playlist: Playlist): List<Song> = playlist.songIds.mapNotNull { songsById[it] }

    fun createPlaylist(name: String, songs: List<Song> = emptyList()): Playlist {
        val p = playlistStore.create(name.trim().ifEmpty { playlistStore.uniqueName("Nova playlist") }, songs.map { it.id })
        message(
            when (songs.size) {
                0 -> "Playlist \"${p.name}\" criada"
                1 -> "Adicionada à nova playlist \"${p.name}\""
                else -> "${songs.size} músicas na nova playlist \"${p.name}\""
            },
        )
        organize(songs.map { it.id }, p.name)
        return p
    }

    fun suggestPlaylistName() = playlistStore.uniqueName("Nova playlist")

    fun renamePlaylist(id: String, name: String) {
        val old = playlistStore.get(id)?.name ?: return
        val new = name.trim()
        if (new.isEmpty() || new == old) return
        playlistStore.rename(id, new)
        // A pasta da playlist (Música/Music Player/<nome>) acompanha o nome novo.
        viewModelScope.launch(Dispatchers.IO) { MusicFolders.renameFolder(getApplication(), old, new) }
    }

    /** Excluir a playlist não apaga as músicas: a pasta dela continua no celular. */
    fun deletePlaylist(id: String) {
        val name = playlistStore.get(id)?.name ?: return
        playlistStore.delete(id)
        message("Playlist \"$name\" excluída (as músicas continuam no celular)")
    }

    fun addToPlaylist(playlistId: String, songs: List<Song>) {
        val p = playlistStore.get(playlistId) ?: return
        val added = playlistStore.add(playlistId, songs.map { it.id })
        message(
            when {
                added == 0 -> if (songs.size == 1) "Já está em \"${p.name}\"" else "Já estão em \"${p.name}\""
                added == 1 -> "Adicionada a \"${p.name}\""
                else -> "$added músicas adicionadas a \"${p.name}\""
            },
        )
        organize(songs.map { it.id }, p.name)
    }

    fun removeFromPlaylist(playlistId: String, songs: List<Song>) {
        val ids = songs.map { it.id }.toSet()
        playlistStore.removeAll(playlistId, ids)
        if (ids.size > 1) message("${ids.size} músicas tiradas da playlist")
    }

    /** Músicas baixadas pelo app que estão soltas vão para a pasta da playlist (as outras ficam onde estão). */
    private fun organize(songIds: List<Long>, playlistName: String) {
        if (songIds.isEmpty()) return
        viewModelScope.launch(Dispatchers.IO) { MusicFolders.moveLooseInto(getApplication(), songIds, playlistName) }
    }

    /**
     * Pede ao Android para apagar os arquivos (ele mostra a confirmação). Devolve o pedido para a tela abrir,
     * ou null se não há o que apagar. No Android 10 ou mais antigo apaga direto só o que o app criou.
     */
    fun deleteRequest(songs: List<Song>): android.app.PendingIntent? {
        if (songs.isEmpty()) return null
        val app = getApplication<Application>()
        if (android.os.Build.VERSION.SDK_INT >= 30) {
            return MediaStore.createDeleteRequest(app.contentResolver, songs.map { it.uri })
        }
        viewModelScope.launch {
            val deleted = withContext(Dispatchers.IO) {
                songs.filter { s -> runCatching { app.contentResolver.delete(s.uri, null, null) > 0 }.getOrDefault(false) }
            }
            onSongsDeleted(deleted.map { it.id })
        }
        return null
    }

    /** Depois de apagar: tira das playlists e da fila (a biblioteca se atualiza sozinha). */
    fun onSongsDeleted(ids: List<Long>) {
        if (ids.isEmpty()) return
        val set = ids.toSet()
        playlistStore.removeEverywhere(set)
        controller?.let { c ->
            for (i in c.mediaItemCount - 1 downTo 0) {
                if (c.getMediaItemAt(i).mediaId.toLongOrNull() in set) c.removeMediaItem(i)
            }
        }
        message(if (ids.size == 1) "Música apagada do celular" else "${ids.size} músicas apagadas do celular")
    }

    /** Recebe posições da lista exibida (só músicas que existem) e converte para a lista guardada. */
    fun movePlaylistSong(playlistId: String, fromSongId: Long, toSongId: Long) {
        val p = playlistStore.get(playlistId) ?: return
        playlistStore.move(playlistId, p.songIds.indexOf(fromSongId), p.songIds.indexOf(toSongId))
    }

    fun playPlaylist(playlist: Playlist, shuffle: Boolean, startIndex: Int = -1) {
        val songs = songsOf(playlist)
        if (songs.isEmpty()) return message("Essa playlist está vazia")
        val c = controller ?: return
        c.shuffleModeEnabled = shuffle
        playFrom(songs, if (startIndex >= 0) startIndex else if (shuffle) songs.indices.random() else 0)
    }

    /** Chamado pela tela só enquanto ela está visível (não gasta bateria com a tela desligada). */
    fun tickPosition() {
        controller?.let { _positionMs.value = it.currentPosition.coerceAtLeast(0) }
    }

    // ---------- Estado ----------

    private fun refresh() {
        val c = controller ?: return
        val id = c.currentMediaItem?.mediaId?.toLongOrNull()
        val song = id?.let { songsById[it] }
        val previous = _ui.value.current
        _ui.value = PlayerUi(
            current = song,
            isPlaying = c.isPlaying,
            durationMs = c.duration.takeIf { it > 0 } ?: (song?.durationMs ?: 0),
            shuffle = c.shuffleModeEnabled,
            repeatMode = c.repeatMode,
        )
        _positionMs.value = c.currentPosition.coerceAtLeast(0)
        _queue.value = buildQueue(c)
        if (song?.id != previous?.id) loadCover(song)
    }

    private fun loadCover(song: Song?) {
        coverJob?.cancel()
        coverJob = viewModelScope.launch {
            val bitmap = song?.let { Artwork.load(getApplication(), it, 800) }
            _cover.value = bitmap
            _coverColor.value = Artwork.backgroundColor(bitmap)
        }
    }

    override fun onCleared() {
        runCatching { getApplication<Application>().contentResolver.unregisterContentObserver(mediaObserver) }
        controller?.removeListener(playerListener)
        controllerFuture?.let { MediaController.releaseFuture(it) }
        super.onCleared()
    }
}
