package com.musicplayer.app.data

import android.content.ContentUris
import android.content.Context
import android.net.Uri
import android.os.Build
import android.provider.MediaStore
import androidx.media3.common.MediaItem
import androidx.media3.common.MediaMetadata

/** Uma música do celular, como o Android a conhece (MediaStore). */
data class Song(
    val id: Long,
    val title: String,
    val artist: String,
    val album: String,
    val durationMs: Long,
) {
    val uri: Uri get() = ContentUris.withAppendedId(MediaStore.Audio.Media.EXTERNAL_CONTENT_URI, id)

    fun toMediaItem(): MediaItem = MediaItem.Builder()
        .setMediaId(id.toString())
        .setUri(uri)
        .setMediaMetadata(
            MediaMetadata.Builder()
                .setTitle(title)
                .setArtist(artist)
                .setAlbumTitle(album)
                .setIsPlayable(true)
                .setIsBrowsable(false)
                .build(),
        )
        .build()
}

/**
 * Lê as músicas pelo índice do próprio Android: é instantâneo, sem varrer pastas,
 * e já inclui músicas de qualquer pasta (Download, Music, cartão SD…).
 */
object MusicRepository {

    private const val MIN_DURATION_MS = 20_000 // ignora toques e áudios curtos de WhatsApp

    private val projection = arrayOf(
        MediaStore.Audio.Media._ID,
        MediaStore.Audio.Media.TITLE,
        MediaStore.Audio.Media.ARTIST,
        MediaStore.Audio.Media.ALBUM,
        MediaStore.Audio.Media.DURATION,
    )

    /**
     * O que conta como música da biblioteca: marcado como música, com 20 s ou mais, e fora das
     * pastas do WhatsApp (o Android marca alguns áudios dele como música) e das gravações de voz.
     */
    private val libraryFilter: String = buildString {
        append("${MediaStore.Audio.Media.IS_MUSIC} != 0 AND ${MediaStore.Audio.Media.DURATION} >= $MIN_DURATION_MS")
        if (Build.VERSION.SDK_INT >= 29) {
            append(" AND (${MediaStore.Audio.Media.RELATIVE_PATH} IS NULL OR ${MediaStore.Audio.Media.RELATIVE_PATH} NOT LIKE '%WhatsApp%')")
        } else {
            @Suppress("DEPRECATION")
            append(" AND ${MediaStore.Audio.Media.DATA} NOT LIKE '%WhatsApp%'")
        }
        if (Build.VERSION.SDK_INT >= 31) append(" AND ${MediaStore.Audio.Media.IS_RECORDING} = 0")
    }

    fun loadSongs(context: Context): List<Song> =
        query(context, selection = libraryFilter, args = null).sortedBy { it.title.lowercase() }

    /** Usado para restaurar a fila: aplica o mesmo filtro (áudio de WhatsApp não volta para a fila). */
    fun songsByIds(context: Context, ids: List<Long>): Map<Long, Song> {
        if (ids.isEmpty()) return emptyMap()
        // Em blocos, para não estourar o limite de parâmetros do SQLite.
        return ids.distinct().chunked(500).flatMap { chunk ->
            query(
                context,
                selection = "$libraryFilter AND ${MediaStore.Audio.Media._ID} IN (${chunk.joinToString(",") { "?" }})",
                args = chunk.map { it.toString() }.toTypedArray(),
            )
        }.associateBy { it.id }
    }

    /** As músicas vêm da tela só com o ID; o serviço completa o endereço do arquivo. */
    fun withUri(item: MediaItem): MediaItem {
        if (item.localConfiguration != null) return item
        val id = item.mediaId.toLongOrNull() ?: return item
        return item.buildUpon()
            .setUri(ContentUris.withAppendedId(MediaStore.Audio.Media.EXTERNAL_CONTENT_URI, id))
            .build()
    }

    private fun query(context: Context, selection: String, args: Array<String>?): List<Song> {
        val songs = ArrayList<Song>()
        context.contentResolver.query(
            MediaStore.Audio.Media.EXTERNAL_CONTENT_URI, projection, selection, args, null,
        )?.use { c ->
            val idCol = c.getColumnIndexOrThrow(MediaStore.Audio.Media._ID)
            val titleCol = c.getColumnIndexOrThrow(MediaStore.Audio.Media.TITLE)
            val artistCol = c.getColumnIndexOrThrow(MediaStore.Audio.Media.ARTIST)
            val albumCol = c.getColumnIndexOrThrow(MediaStore.Audio.Media.ALBUM)
            val durCol = c.getColumnIndexOrThrow(MediaStore.Audio.Media.DURATION)
            while (c.moveToNext()) {
                var song = Song(
                    id = c.getLong(idCol),
                    title = c.getString(titleCol)?.takeIf { it.isNotBlank() }?.let(Id3Reader::normalize) ?: "Sem título",
                    artist = c.getString(artistCol)?.takeIf { it.isNotBlank() && it != "<unknown>" }?.let(Id3Reader::normalize)
                        ?: "Artista desconhecido",
                    album = c.getString(albumCol)?.takeIf { it != "<unknown>" }?.let(Id3Reader::normalize) ?: "",
                    durationMs = c.getLong(durCol),
                )
                if (Id3Reader.looksGarbled(song.title + song.artist + song.album)) song = fixFromFile(context, song)
                songs += song
            }
        }
        return songs
    }

    /** Nome embaralhado pelo leitor do sistema (HyperOS): relê as tags direto do arquivo. */
    private fun fixFromFile(context: Context, song: Song): Song {
        val tags = Id3Reader.read(context, song.uri) ?: return song
        return song.copy(
            title = tags.title ?: song.title,
            artist = tags.artist ?: song.artist,
            album = tags.album ?: song.album,
        )
    }
}
