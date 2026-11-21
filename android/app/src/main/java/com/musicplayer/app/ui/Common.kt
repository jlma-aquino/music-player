package com.musicplayer.app.ui

import android.graphics.Bitmap
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.produceState
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.musicplayer.app.data.Artwork
import com.musicplayer.app.data.Song

val AppBackground = Color(0xFF0F0F12)
val SurfaceColor = Color(0xFF1E1F24)
val SecondaryText = Color(0xB3FFFFFF)
val Accent = Color(0xFFFF5252) // destaque da música atual (vermelho, como o YouTube Music)

fun formatTime(ms: Long): String {
    val total = (ms / 1000).coerceAtLeast(0)
    val h = total / 3600
    val m = (total % 3600) / 60
    val s = total % 60
    return if (h > 0) "%d:%02d:%02d".format(h, m, s) else "%d:%02d".format(m, s)
}

/** Capa pequena de uma música (lista, mini player). Carrega em segundo plano, com cache. */
@Composable
fun SongThumbnail(song: Song?, size: Dp, corner: Dp = 6.dp) {
    val context = LocalContext.current
    val bitmap by produceState<Bitmap?>(initialValue = null, song?.id) {
        value = song?.let { Artwork.load(context, it, 144) }
    }
    CoverBox(bitmap, Modifier.size(size), corner)
}

@Composable
fun CoverBox(bitmap: Bitmap?, modifier: Modifier, corner: Dp) {
    Box(
        modifier = modifier.clip(RoundedCornerShape(corner)).background(Color(0xFF33343B)),
        contentAlignment = Alignment.Center,
    ) {
        if (bitmap != null) {
            Image(
                bitmap = bitmap.asImageBitmap(),
                contentDescription = null,
                contentScale = ContentScale.Crop,
                modifier = Modifier.fillMaxSize(),
            )
        } else {
            Icon(AppIcons.MusicNote, contentDescription = null, tint = Color(0x80FFFFFF))
        }
    }
}
