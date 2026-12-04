package com.musicplayer.app.download

import android.content.Context
import android.net.Uri
import androidx.core.content.edit
import com.musicplayer.app.data.PlaylistStore
import com.yausername.ffmpeg.FFmpeg
import com.yausername.youtubedl_android.YoutubeDL
import com.yausername.youtubedl_android.YoutubeDLRequest
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.Semaphore
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.sync.withPermit
import java.io.File
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicInteger
import kotlin.math.abs

enum class DlState { Queued, Searching, Downloading, Converting, Done, Failed, Canceled }

/** Uma música na fila de downloads. */
data class DownloadJob(
    val id: String = UUID.randomUUID().toString(),
    val title: String,
    /** Link do vídeo; nulo quando veio do Spotify e ainda precisa ser procurado. */
    val url: String? = null,
    val knownArtist: String? = null,
    val knownTitle: String? = null,
    val knownDurationSeconds: Int = 0,
    val playlistId: String? = null,
    /** Lote (um link) e posição nele: mantém a ordem da playlist mesmo baixando em paralelo. */
    val batch: Int = 0,
    val index: Int = 0,
    val state: DlState = DlState.Queued,
    val progress: Float = 0f,
    val detail: String = "",
    val songId: Long? = null,
) {
    val isActive get() = state == DlState.Searching || state == DlState.Downloading || state == DlState.Converting
    val canCancel get() = state == DlState.Queued || isActive
    val canRetry get() = state == DlState.Failed || state == DlState.Canceled

    val statusText: String
        get() = when (state) {
            DlState.Queued -> "Na fila"
            DlState.Searching -> "Procurando no YouTube…"
            DlState.Downloading -> if (progress <= 0f) "Preparando…" else "Baixando · ${progress.toInt()}%"
            DlState.Converting -> "Convertendo para MP3…"
            DlState.Done -> "Pronto"
            DlState.Failed -> "Erro: $detail"
            DlState.Canceled -> "Cancelado"
        }
}

/** Para onde vão as músicas baixadas (sempre entram na biblioteca). */
sealed interface DownloadTarget {
    data object NewFromLink : DownloadTarget
    data object LibraryOnly : DownloadTarget
    data class Existing(val playlistId: String, val name: String) : DownloadTarget
}

/**
 * Fila de downloads com yt-dlp no próprio celular (mesmo método do PC): até 3 ao mesmo tempo,
 * MP3 com capa e tags, salvo em Música/Music Player. Roda fora da tela; o DownloadService mantém
 * o app vivo (com notificação) enquanto houver downloads.
 */
object Downloader {

    private const val MAX_PARALLEL = 3
    private const val UPDATE_EVERY_MS = 24L * 60 * 60 * 1000 // atualiza o yt-dlp no máximo 1x por dia

    private lateinit var app: Context
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val slots = Semaphore(MAX_PARALLEL)
    private val initLock = Mutex()
    private val running = ConcurrentHashMap<String, Job>()
    private val batches = AtomicInteger(0)
    @Volatile private var ready = false

    private val _jobs = MutableStateFlow<List<DownloadJob>>(emptyList())
    val jobs: StateFlow<List<DownloadJob>> = _jobs.asStateFlow()

    /** "Preparando o baixador…", "Atualizando o yt-dlp…" etc. Vazio quando pronto. */
    private val _toolStatus = MutableStateFlow("")
    val toolStatus: StateFlow<String> = _toolStatus.asStateFlow()

    fun init(context: Context) {
        if (!::app.isInitialized) app = context.applicationContext
    }

    // ---------- Ferramentas ----------

    private suspend fun ensureReady() = initLock.withLock {
        if (ready) return@withLock
        _toolStatus.value = "Preparando o baixador (só demora na primeira vez)…"
        try {
            YoutubeDL.getInstance().init(app)
            FFmpeg.getInstance().init(app)
            val prefs = app.getSharedPreferences("downloads", Context.MODE_PRIVATE)
            if (System.currentTimeMillis() - prefs.getLong("ytdlpUpdated", 0) > UPDATE_EVERY_MS) {
                _toolStatus.value = "Atualizando o yt-dlp…"
                runCatching { YoutubeDL.getInstance().updateYoutubeDL(app, YoutubeDL.UpdateChannel.STABLE) }
                    .onSuccess { prefs.edit { putLong("ytdlpUpdated", System.currentTimeMillis()) } }
            }
            ready = true
        } finally {
            _toolStatus.value = ""
        }
    }

    /** Botão "Atualizar yt-dlp" (quando o YouTube muda algo e os downloads começam a falhar). */
    fun updateNow(onResult: (String) -> Unit) {
        scope.launch {
            ensureReady()
            _toolStatus.value = "Atualizando o yt-dlp…"
            val r = runCatching { YoutubeDL.getInstance().updateYoutubeDL(app, YoutubeDL.UpdateChannel.STABLE) }
            _toolStatus.value = ""
            onResult(
                r.fold(
                    { s -> if (s == YoutubeDL.UpdateStatus.ALREADY_UP_TO_DATE) "O yt-dlp já está na versão mais nova." else "yt-dlp atualizado: ${YoutubeDL.getInstance().versionName(app)}" },
                    { e -> "Não foi possível atualizar: ${e.message}" },
                ),
            )
        }
    }

    // ---------- Ler links ----------

    /** Lê o link (YouTube ou Spotify), cria a playlist se for o caso e põe tudo na fila. Devolve uma mensagem. */
    suspend fun addLink(link: String, target: DownloadTarget): String {
        val text = link.trim()
        val batch = batches.incrementAndGet()
        val jobs: List<DownloadJob>
        var collection: String? = null

        if (SpotifyReader.isSpotifyLink(text)) {
            val sp = SpotifyReader.read(text)
            collection = if (sp.kind == "track") null else sp.name
            val pid = playlistFor(target, collection)
            jobs = sp.tracks.mapIndexed { i, t ->
                DownloadJob(
                    title = if (t.artist.isEmpty()) t.title else "${t.artist} — ${t.title}",
                    knownArtist = t.artist, knownTitle = t.title, knownDurationSeconds = t.durationSeconds,
                    playlistId = pid, batch = batch, index = i,
                )
            }
        } else {
            val uri = Uri.parse(text)
            if (uri.scheme != "http" && uri.scheme != "https") throw IllegalArgumentException("cole um link do YouTube ou do Spotify")
            val single = uri.getQueryParameter("v") != null || uri.host.orEmpty().contains("youtu.be") || uri.path.orEmpty().startsWith("/shorts/")
            if (single) {
                jobs = listOf(DownloadJob(title = text, url = text, playlistId = playlistFor(target, null), batch = batch))
            } else {
                ensureReady()
                val out = YoutubeDL.getInstance().execute(
                    YoutubeDLRequest(text).apply {
                        addOption("--flat-playlist")
                        addOption("--print", "%(webpage_url,url)s\t%(title)s\t%(playlist_title|)s")
                    },
                ).out
                val entries = out.lines().map { it.split('\t') }.filter { it.size >= 2 && it[0].startsWith("http") }
                if (entries.isEmpty()) throw IllegalStateException("não encontrei nada para baixar nesse link")
                collection = entries.firstNotNullOfOrNull { it.getOrNull(2)?.takeIf { s -> s.isNotBlank() } }
                val pid = playlistFor(target, collection)
                jobs = entries.mapIndexed { i, e -> DownloadJob(title = e[1], url = e[0], playlistId = pid, batch = batch, index = i) }
            }
        }

        enqueue(jobs)
        val count = if (jobs.size == 1) "1 música" else "${jobs.size} músicas"
        val playlistName = jobs.firstOrNull()?.playlistId?.let { PlaylistStore.get(app).get(it)?.name }
        return "$count na fila de downloads" + (playlistName?.let { " → playlist \"$it\"" } ?: "")
    }

    private fun playlistFor(target: DownloadTarget, collection: String?): String? = when (target) {
        DownloadTarget.LibraryOnly -> null
        is DownloadTarget.Existing -> target.playlistId
        DownloadTarget.NewFromLink -> collection?.let { PlaylistStore.get(app).run { create(uniqueName(it)).id } }
    }

    // ---------- Fila ----------

    private fun enqueue(list: List<DownloadJob>) {
        _jobs.update { it + list }
        list.forEach(::start)
        DownloadService.start(app)
    }

    private fun start(job: DownloadJob) {
        running[job.id] = scope.launch { slots.withPermit { run(job.id) } }
    }

    fun cancel(id: String) {
        val job = _jobs.value.firstOrNull { it.id == id } ?: return
        if (!job.canCancel) return
        set(id) { it.copy(state = DlState.Canceled) }
        runCatching { YoutubeDL.getInstance().destroyProcessById(id) }
        running.remove(id)?.cancel()
    }

    fun cancelAll() = _jobs.value.filter { it.canCancel }.forEach { cancel(it.id) }

    fun retry(id: String) {
        val job = _jobs.value.firstOrNull { it.id == id } ?: return
        if (!job.canRetry) return
        set(id) { it.copy(state = DlState.Queued, progress = 0f, detail = "") }
        start(job)
        DownloadService.start(app)
    }

    fun clearFinished() = _jobs.update { list -> list.filterNot { it.state == DlState.Done || it.state == DlState.Canceled } }

    private fun set(id: String, change: (DownloadJob) -> DownloadJob) =
        _jobs.update { list -> list.map { if (it.id == id) change(it) else it } }

    private fun current(id: String) = _jobs.value.firstOrNull { it.id == id }

    private suspend fun run(id: String) {
        val start = current(id) ?: return
        if (start.state != DlState.Queued) return
        val work = File(app.cacheDir, "dl/$id")
        try {
            ensureReady()
            var url = start.url
            if (url == null) {
                set(id) { it.copy(state = DlState.Searching) }
                url = search(start) ?: throw IllegalStateException("não achei essa música no YouTube")
                set(id) { it.copy(url = url) }
            }
            if (current(id)?.state == DlState.Canceled) return

            set(id) { it.copy(state = DlState.Downloading, progress = 0f) }
            work.deleteRecursively(); work.mkdirs()
            val file = download(current(id)!!, url, work)

            // Música de playlist vai para a pasta dela (Música/Music Player/<playlist>).
            val folder = start.playlistId?.let { PlaylistStore.get(app).get(it)?.name }
            val songId = MediaPublisher.publish(app, file, folder)
            set(id) { it.copy(state = DlState.Done, progress = 100f, songId = songId, title = titleFrom(it, file)) }
            addToPlaylist(current(id)!!)
        } catch (e: YoutubeDL.CanceledException) {
            set(id) { it.copy(state = DlState.Canceled) }
        } catch (e: kotlinx.coroutines.CancellationException) {
            set(id) { if (it.state == DlState.Canceled) it else it.copy(state = DlState.Canceled) }
        } catch (e: Exception) {
            if (current(id)?.state != DlState.Canceled) set(id) { it.copy(state = DlState.Failed, detail = shortError(e)) }
        } finally {
            work.deleteRecursively()
            running.remove(id)
        }
    }

    /**
     * Procura a música do Spotify no YouTube Music (aba Músicas: áudio oficial, sem clipe).
     * Entre os 5 primeiros, prefere o de duração mais parecida com a do Spotify (±15 s).
     */
    private fun search(job: DownloadJob): String? {
        val query = "${job.knownArtist.orEmpty()} ${job.knownTitle.orEmpty()}".trim()
        val sources = listOf("https://music.youtube.com/search?q=${Uri.encode(query)}#songs", "ytsearch5:$query")
        for (source in sources) {
            val out = runCatching {
                YoutubeDL.getInstance().execute(
                    YoutubeDLRequest(source).apply {
                        addOption("--flat-playlist")
                        addOption("--playlist-items", "1:5")
                        addOption("--print", "%(id)s\t%(duration|0)s")
                    },
                    job.id,
                ).out
            }.getOrElse { if (it is YoutubeDL.CanceledException) throw it else return@getOrElse "" }
            val candidates = out.lines().map { it.split('\t') }.filter { it.size == 2 && it[0].length == 11 }
                .map { it[0] to (it[1].toDoubleOrNull() ?: 0.0) }
            if (candidates.isEmpty()) continue
            var best = candidates.first()
            if (job.knownDurationSeconds > 0) {
                candidates.filter { it.second > 0 && abs(it.second - job.knownDurationSeconds) <= 15 }
                    .minByOrNull { abs(it.second - job.knownDurationSeconds) }?.let { best = it }
            }
            return "https://www.youtube.com/watch?v=${best.first}"
        }
        return null
    }

    private fun download(job: DownloadJob, url: String, work: File): File {
        val request = YoutubeDLRequest(url).apply {
            if (job.knownTitle != null) {
                // Veio do Spotify: grava título e artistas exatos do Spotify.
                addOption("--parse-metadata", "%(title)s:(?P<artist>.+)")
                addCommands(listOf("--replace-in-metadata", "title", ".+", replacement(job.knownTitle)))
                addCommands(listOf("--replace-in-metadata", "artist", ".+", replacement(job.knownArtist.orEmpty().ifBlank { "Artista desconhecido" })))
            } else {
                // Vídeo do YouTube: limpa o título e separa "Artista - Música" (igual ao PC).
                addCommands(listOf("--replace-in-metadata", "title", "\\s*[|｜].*$", ""))
                addCommands(
                    listOf(
                        "--replace-in-metadata", "title",
                        "(?i)\\s*[\\(\\[][^\\)\\]]*(official|oficial|video|vídeo|clipe|lyric|letra|audio|áudio|visualizer|ncs release)[^\\)\\]]*[\\)\\]]", "",
                    ),
                )
                addOption("--parse-metadata", "title:(?P<artist>.+?)\\s+[-–—]\\s+(?P<title>.+)")
            }
            addOption("--no-playlist")
            addOption("-f", "bestaudio/best")
            addOption("-x")
            addOption("--audio-format", "mp3")
            addOption("--audio-quality", "0")
            addOption("--embed-metadata")
            addOption("--embed-thumbnail")
            addOption("--convert-thumbnails", "jpg")
            // Capa quadrada: corta as bordas da miniatura 16:9 do YouTube.
            addOption("--ppa", "ThumbnailsConvertor+FFmpeg_o:-c:v mjpeg -vf crop=\"'if(gt(ih,iw),iw,ih)':'if(gt(iw,ih),ih,iw)'\"")
            addOption("--no-mtime")
            addOption("--progress")
            addOption("--newline")
            addOption("-P", work.absolutePath)
            addOption("-o", "%(artist,creator,uploader)s - %(title)s.%(ext)s")
            addOption("--print", "after_move:@@FILE %(filepath)s")
        }
        var last = -1
        val response = YoutubeDL.getInstance().execute(request, job.id) { progress, _, _ ->
            val p = progress.toInt()
            if (p != last) {
                last = p
                set(job.id) { if (it.state == DlState.Downloading || it.state == DlState.Converting) it.copy(progress = progress, state = if (p >= 100) DlState.Converting else DlState.Downloading) else it }
            }
        }
        val path = response.out.lines().lastOrNull { it.startsWith("@@FILE ") }?.removePrefix("@@FILE ")?.trim()
        val file = path?.let(::File)?.takeIf { it.exists() }
            ?: work.listFiles()?.firstOrNull { it.extension.equals("mp3", true) }
            ?: throw IllegalStateException("o yt-dlp terminou mas o arquivo não apareceu")
        return file
    }

    /** Texto literal para o "substituir" do yt-dlp (Python): só a barra invertida precisa de escape. */
    private fun replacement(s: String) = s.replace("\\", "\\\\")

    private fun titleFrom(job: DownloadJob, file: File) =
        if (job.knownTitle != null) job.title else file.nameWithoutExtension.replace(" - ", " — ")

    /** Downloads em paralelo terminam fora de ordem: entra antes da primeira música do mesmo link que vem depois. */
    private fun addToPlaylist(job: DownloadJob) {
        val pid = job.playlistId ?: return
        val songId = job.songId?.takeIf { it > 0 } ?: return
        val store = PlaylistStore.get(app)
        val playlist = store.get(pid) ?: return
        val later = _jobs.value.filter { it.batch == job.batch && it.index > job.index && it.state == DlState.Done }
            .mapNotNull { it.songId }.toSet()
        val pos = playlist.songIds.indexOfFirst { it in later }.let { if (it < 0) playlist.songIds.size else it }
        store.insertAt(pid, pos, songId)
    }

    private fun shortError(e: Exception): String {
        val msg = e.message.orEmpty()
        val line = msg.lines().lastOrNull { it.startsWith("ERROR:") }?.removePrefix("ERROR:")?.trim()
            ?: msg.lines().firstOrNull { it.isNotBlank() }.orEmpty()
        return line.take(200).ifBlank { e.javaClass.simpleName }
    }
}
