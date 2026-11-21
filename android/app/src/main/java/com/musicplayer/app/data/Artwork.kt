package com.musicplayer.app.data

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.media.MediaMetadataRetriever
import android.os.Build
import android.util.LruCache
import android.util.Size
import androidx.compose.ui.graphics.Color
import androidx.core.graphics.ColorUtils
import androidx.palette.graphics.Palette
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

/**
 * Capas das músicas (a imagem embutida no arquivo), com cache em memória limitado
 * para a lista rolar lisa sem gastar muita RAM.
 */
object Artwork {

    /** Fundo quando a música não tem capa (o mesmo cinza-azulado do PC). */
    val DefaultBackground = Color(0xFF2B2D36)

    private val cache = object : LruCache<String, Bitmap>(24 * 1024 * 1024) { // até ~24 MB de capas
        override fun sizeOf(key: String, value: Bitmap) = value.byteCount
    }
    private val missing = HashSet<String>()

    suspend fun load(context: Context, song: Song, sizePx: Int): Bitmap? {
        val key = "${song.id}:$sizePx"
        cache.get(key)?.let { return it }
        if (synchronized(missing) { key in missing }) return null
        return withContext(Dispatchers.IO) {
            val bitmap = runCatching {
                if (Build.VERSION.SDK_INT >= 29) {
                    context.contentResolver.loadThumbnail(song.uri, Size(sizePx, sizePx), null)
                } else {
                    legacyLoad(context, song, sizePx)
                }
            }.getOrNull()
            if (bitmap != null) cache.put(key, bitmap) else synchronized(missing) { missing += key }
            bitmap
        }
    }

    private fun legacyLoad(context: Context, song: Song, sizePx: Int): Bitmap? {
        val retriever = MediaMetadataRetriever()
        return try {
            retriever.setDataSource(context, song.uri)
            val bytes = retriever.embeddedPicture ?: return null
            val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
            BitmapFactory.decodeByteArray(bytes, 0, bytes.size, bounds)
            var sample = 1
            while (bounds.outWidth / (sample * 2) >= sizePx) sample *= 2
            BitmapFactory.decodeByteArray(bytes, 0, bytes.size, BitmapFactory.Options().apply { inSampleSize = sample })
        } finally {
            retriever.release()
        }
    }

    /**
     * Cor de fundo da tela "Tocando agora" (mesma ideia do PC e do YouTube Music):
     * a cor viva mais marcante da capa, com a luminosidade fixada em ~30% para o texto branco ficar legível.
     */
    suspend fun backgroundColor(bitmap: Bitmap?): Color = withContext(Dispatchers.Default) {
        if (bitmap == null) return@withContext DefaultBackground
        val palette = Palette.from(bitmap).maximumColorCount(16).generate()
        val swatch = palette.vibrantSwatch ?: palette.dominantSwatch ?: palette.mutedSwatch
            ?: return@withContext DefaultBackground
        val hsl = FloatArray(3)
        ColorUtils.colorToHSL(swatch.rgb, hsl)
        hsl[1] = hsl[1].coerceAtMost(0.6f)
        hsl[2] = 0.30f
        Color(ColorUtils.HSLToColor(hsl))
    }
}
