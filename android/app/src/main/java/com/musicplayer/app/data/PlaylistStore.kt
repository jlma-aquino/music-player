package com.musicplayer.app.data

import android.content.Context
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.util.UUID

/** Uma playlist: nome e as músicas (pelo ID do Android), na ordem escolhida. */
data class Playlist(val id: String, val name: String, val songIds: List<Long>)

/**
 * Playlists salvas num arquivo JSON dentro do app (sem banco de dados: o app fica mais leve).
 * Mudanças seguidas (ex.: arrastar várias vezes) viram uma gravação só.
 */
class PlaylistStore private constructor(context: Context) {

    companion object {
        @Volatile private var instance: PlaylistStore? = null

        /** Uma só para o app inteiro (tela e downloads em segundo plano mexem nas mesmas playlists). */
        fun get(context: Context): PlaylistStore =
            instance ?: synchronized(this) { instance ?: PlaylistStore(context.applicationContext).also { instance = it } }
    }

    private val file = File(context.filesDir, "playlists.json")
    @Volatile private var loaded = false
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private var saveJob: Job? = null

    private val _playlists = MutableStateFlow<List<Playlist>>(emptyList())
    val playlists: StateFlow<List<Playlist>> = _playlists.asStateFlow()

    suspend fun load() = withContext(Dispatchers.IO) {
        if (loaded) return@withContext
        loaded = true
        if (!file.exists()) return@withContext
        val list = runCatching {
            val arr = JSONArray(file.readText())
            (0 until arr.length()).map { i ->
                val o = arr.getJSONObject(i)
                val ids = o.getJSONArray("songs")
                Playlist(
                    id = o.getString("id"),
                    name = o.getString("name"),
                    songIds = (0 until ids.length()).map { ids.getLong(it) },
                )
            }
        }.getOrDefault(emptyList())
        _playlists.value = list
    }

    fun get(id: String): Playlist? = _playlists.value.firstOrNull { it.id == id }

    fun create(name: String, songIds: List<Long> = emptyList()): Playlist {
        val playlist = Playlist(UUID.randomUUID().toString(), name, songIds.distinct())
        change { it + playlist }
        return playlist
    }

    fun rename(id: String, name: String) = change { list -> list.map { if (it.id == id) it.copy(name = name) else it } }

    fun delete(id: String) = change { list -> list.filterNot { it.id == id } }

    /** Adiciona no fim (sem repetir). Devolve quantas entraram. */
    fun add(id: String, songIds: List<Long>): Int {
        var added = 0
        change { list ->
            list.map { p ->
                if (p.id != id) p else {
                    val new = songIds.distinct().filterNot { it in p.songIds }
                    added = new.size
                    p.copy(songIds = p.songIds + new)
                }
            }
        }
        return added
    }

    /** Coloca a música numa posição (usado pelos downloads para manter a ordem original). */
    fun insertAt(id: String, index: Int, songId: Long) = change { list ->
        list.map { p ->
            if (p.id != id || songId in p.songIds) p
            else p.copy(songIds = p.songIds.toMutableList().apply { add(index.coerceIn(0, size), songId) })
        }
    }

    fun remove(id: String, songId: Long) = removeAll(id, setOf(songId))

    fun removeAll(id: String, songIds: Set<Long>) =
        change { list -> list.map { if (it.id == id) it.copy(songIds = it.songIds.filterNot { s -> s in songIds }) else it } }

    /** Músicas apagadas do celular saem de todas as playlists. */
    fun removeEverywhere(songIds: Set<Long>) =
        change { list -> list.map { p -> if (p.songIds.any { it in songIds }) p.copy(songIds = p.songIds.filterNot { it in songIds }) else p } }

    fun move(id: String, from: Int, to: Int) = change { list ->
        list.map { p ->
            if (p.id != id || from !in p.songIds.indices || to !in p.songIds.indices) p
            else p.copy(songIds = p.songIds.toMutableList().apply { add(to, removeAt(from)) })
        }
    }

    fun uniqueName(base: String): String {
        val names = _playlists.value.map { it.name.lowercase() }.toSet()
        if (base.lowercase() !in names) return base
        var i = 2
        while ("$base $i".lowercase() in names) i++
        return "$base $i"
    }

    private fun change(transform: (List<Playlist>) -> List<Playlist>) {
        _playlists.update(transform)
        saveJob?.cancel()
        saveJob = scope.launch {
            delay(300)
            write(_playlists.value)
        }
    }

    private fun write(list: List<Playlist>) {
        val arr = JSONArray()
        list.forEach { p ->
            arr.put(JSONObject().put("id", p.id).put("name", p.name).put("songs", JSONArray(p.songIds)))
        }
        // Grava num arquivo temporário e troca: não corrompe se o app fechar no meio.
        val tmp = File(file.parentFile, file.name + ".tmp")
        tmp.writeText(arr.toString())
        tmp.renameTo(file)
    }
}
