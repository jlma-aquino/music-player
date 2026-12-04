package com.musicplayer.app.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

/**
 * Barra do modo seleção (aparece por cima do título da tela): quantas marcadas, marcar todas
 * e as ações. [onRemoveFromPlaylist] só existe dentro de uma playlist.
 */
@Composable
fun SelectionBar(
    count: Int,
    onClose: () -> Unit,
    onSelectAll: () -> Unit,
    onAddToPlaylist: () -> Unit,
    onRemoveFromPlaylist: (() -> Unit)?,
    onDelete: () -> Unit,
    modifier: Modifier = Modifier,
) {
    Row(
        modifier.fillMaxWidth().background(SurfaceColor).statusBarsPadding().padding(horizontal = 4.dp, vertical = 6.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        IconButton(onClick = onClose) { Icon(AppIcons.Close, contentDescription = "Cancelar seleção", tint = Color.White) }
        Text(
            if (count == 1) "1 marcada" else "$count marcadas",
            color = Color.White, fontSize = 18.sp, fontWeight = FontWeight.SemiBold,
            modifier = Modifier.weight(1f).padding(start = 4.dp),
        )
        IconButton(onClick = onSelectAll) { Icon(AppIcons.SelectAll, contentDescription = "Marcar todas", tint = Color.White) }
        IconButton(onClick = onAddToPlaylist, enabled = count > 0) {
            Icon(AppIcons.PlaylistAdd, contentDescription = "Adicionar à playlist", tint = if (count > 0) Color.White else SecondaryText)
        }
        if (onRemoveFromPlaylist != null) {
            IconButton(onClick = onRemoveFromPlaylist, enabled = count > 0) {
                Icon(AppIcons.PlaylistRemove, contentDescription = "Tirar da playlist", tint = if (count > 0) Color.White else SecondaryText)
            }
        }
        IconButton(onClick = onDelete, enabled = count > 0) {
            Icon(AppIcons.Delete, contentDescription = "Apagar do celular", tint = if (count > 0) Accent else SecondaryText)
        }
    }
}
