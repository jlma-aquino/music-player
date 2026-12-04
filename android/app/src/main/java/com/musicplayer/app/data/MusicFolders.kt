package com.musicplayer.app.data

import android.content.ContentUris
import android.content.ContentValues
import android.content.Context
import android.os.Build
import android.os.Environment
import android.provider.MediaStore

/**
 * Organização das músicas baixadas pelo app em pastas, uma por playlist:
 *   Música/Music Player/            → baixadas "só para a biblioteca"
 *   Música/Music Player/<playlist>/ → baixadas para uma playlist (ou adicionadas a ela depois)
 *
 * Só mexe em arquivos que o próprio app criou (o Android não deixa mover os outros sem pedir).
 * Uma música em várias playlists fica na pasta da primeira; mover não muda o ID dela,
 * então playlists, fila e "tocando agora" continuam funcionando.
 */
object MusicFolders {

    const val ROOT = "Music Player"
    private const val PREFS = "folders"

    /** Caminho relativo da pasta (o formato do Android: "Music/Music Player/Nome/"). */
    fun relativePath(playlistName: String?): String {
        val base = "${Environment.DIRECTORY_MUSIC}/$ROOT/"
        val folder = playlistName?.let(::safeName)?.takeIf { it.isNotEmpty() } ?: return base
        return "$base$folder/"
    }

    /** Nome de pasta válido: sem / \ : * ? " < > |, sem pontos/espaços nas pontas, até 80 caracteres. */
    fun safeName(name: String): String =
        name.replace(Regex("""[\\/:*?"<>|\p{Cntrl}]"""), " ")
            .replace(Regex("\\s+"), " ")
            .trim(' ', '.')
            .take(80)
            .trim(' ', '.')

    private val supported get() = Build.VERSION.SDK_INT >= 30

    /**
     * Leva para a pasta da playlist as músicas que estão soltas na raiz de Music Player
     * (as que estão em outra pasta, de outra playlist, ficam onde estão). Devolve quantas moveu.
     */
    fun moveLooseInto(context: Context, songIds: Collection<Long>, playlistName: String): Int {
        if (!supported || songIds.isEmpty()) return 0
        val root = relativePath(null)
        val ids = ownedSongs(context, songIds).filterValues { it.equals(root, ignoreCase = true) }.keys
        return move(context, ids, relativePath(playlistName))
    }

    /** Playlist renomeada: a pasta acompanha (move as músicas da pasta antiga para a nova). */
    fun renameFolder(context: Context, oldName: String, newName: String): Int {
        if (!supported) return 0
        val from = relativePath(oldName)
        val to = relativePath(newName)
        if (from.equals(to, ignoreCase = false) || from == relativePath(null)) return 0
        val ids = ownedInFolder(context, from)
        return move(context, ids, to)
    }

    /**
     * Organização inicial (uma vez): cada playlist, na ordem, leva as suas músicas soltas para a pasta dela.
     * Só roda de novo se ainda não terminou (ex.: o app fechou no meio).
     */
    fun migrateOnce(context: Context, playlists: List<Playlist>): Int {
        if (!supported) return 0
        val prefs = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        if (prefs.getBoolean("migrated", false)) return 0
        var moved = 0
        playlists.forEach { p -> moved += moveLooseInto(context, p.songIds, p.name) }
        prefs.edit().putBoolean("migrated", true).apply()
        return moved
    }

    /** id → pasta, só das músicas criadas por este app. */
    private fun ownedSongs(context: Context, songIds: Collection<Long>): Map<Long, String> {
        val out = HashMap<Long, String>()
        songIds.distinct().chunked(400).forEach { chunk ->
            val selection = "${MediaStore.Audio.Media._ID} IN (${chunk.joinToString(",")}) AND " +
                "${MediaStore.MediaColumns.OWNER_PACKAGE_NAME} = ?"
            context.contentResolver.query(
                collection(),
                arrayOf(MediaStore.Audio.Media._ID, MediaStore.MediaColumns.RELATIVE_PATH),
                selection, arrayOf(context.packageName), null,
            )?.use { c ->
                while (c.moveToNext()) out[c.getLong(0)] = c.getString(1).orEmpty()
            }
        }
        return out
    }

    private fun ownedInFolder(context: Context, relativePath: String): List<Long> {
        val ids = ArrayList<Long>()
        context.contentResolver.query(
            collection(),
            arrayOf(MediaStore.Audio.Media._ID),
            "${MediaStore.MediaColumns.RELATIVE_PATH} = ? AND ${MediaStore.MediaColumns.OWNER_PACKAGE_NAME} = ?",
            arrayOf(relativePath, context.packageName), null,
        )?.use { c -> while (c.moveToNext()) ids += c.getLong(0) }
        return ids
    }

    private fun move(context: Context, ids: Collection<Long>, relativePath: String): Int {
        var moved = 0
        val values = ContentValues().apply { put(MediaStore.MediaColumns.RELATIVE_PATH, relativePath) }
        ids.forEach { id ->
            // Arquivo com o mesmo nome na pasta de destino: o Android acrescenta " (1)" sozinho.
            val ok = runCatching {
                context.contentResolver.update(ContentUris.withAppendedId(collection(), id), values, null, null) > 0
            }.getOrDefault(false)
            if (ok) moved++
        }
        return moved
    }

    private fun collection() = MediaStore.Audio.Media.getContentUri(MediaStore.VOLUME_EXTERNAL_PRIMARY)
}
