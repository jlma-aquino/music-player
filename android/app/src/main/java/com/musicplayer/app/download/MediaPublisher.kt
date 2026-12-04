package com.musicplayer.app.download

import android.content.ContentUris
import android.content.ContentValues
import android.content.Context
import android.media.MediaScannerConnection
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import com.musicplayer.app.data.MusicFolders
import java.io.File
import kotlin.coroutines.resume
import kotlinx.coroutines.suspendCancellableCoroutine

/**
 * Coloca o MP3 baixado na pasta pública Música/Music Player (ou na subpasta da playlist), onde qualquer
 * app de música enxerga (e o próprio app pega pela biblioteca). Devolve o ID da música no Android.
 */
object MediaPublisher {

    const val FOLDER = MusicFolders.ROOT

    suspend fun publish(context: Context, file: File, playlistName: String? = null): Long =
        if (Build.VERSION.SDK_INT >= 29) publishModern(context, file, playlistName) else publishLegacy(context, file, playlistName)

    private fun publishModern(context: Context, file: File, playlistName: String?): Long {
        val resolver = context.contentResolver
        val values = ContentValues().apply {
            put(MediaStore.Audio.Media.DISPLAY_NAME, file.name)
            put(MediaStore.Audio.Media.MIME_TYPE, "audio/mpeg")
            put(MediaStore.Audio.Media.RELATIVE_PATH, MusicFolders.relativePath(playlistName))
            put(MediaStore.Audio.Media.IS_PENDING, 1) // invisível até terminar de copiar
        }
        val uri = resolver.insert(MediaStore.Audio.Media.getContentUri(MediaStore.VOLUME_EXTERNAL_PRIMARY), values)
            ?: throw IllegalStateException("o Android não deixou criar o arquivo na pasta Música")
        try {
            resolver.openOutputStream(uri)!!.use { out -> file.inputStream().use { it.copyTo(out) } }
            resolver.update(uri, ContentValues().apply { put(MediaStore.Audio.Media.IS_PENDING, 0) }, null, null)
        } catch (e: Exception) {
            resolver.delete(uri, null, null)
            throw e
        }
        return ContentUris.parseId(uri)
    }

    @Suppress("DEPRECATION")
    private suspend fun publishLegacy(context: Context, file: File, playlistName: String?): Long {
        val dir = File(Environment.getExternalStorageDirectory(), MusicFolders.relativePath(playlistName)).apply { mkdirs() }
        var target = File(dir, file.name)
        var n = 1
        while (target.exists()) target = File(dir, "${file.nameWithoutExtension} ($n).${file.extension}").also { n++ }
        file.copyTo(target)
        return suspendCancellableCoroutine { cont ->
            MediaScannerConnection.scanFile(context, arrayOf(target.absolutePath), arrayOf("audio/mpeg")) { _, uri ->
                cont.resume(uri?.let { ContentUris.parseId(it) } ?: -1L)
            }
        }
    }
}
