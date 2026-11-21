package com.musicplayer.app.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.musicplayer.app.data.Song
import sh.calvin.reorderable.ReorderableItem
import sh.calvin.reorderable.rememberReorderableLazyListState

/**
 * Fila "A seguir" (como no YouTube Music). Tocar numa música pula para ela; o ✕ tira da fila;
 * segurar o ☰ e arrastar reordena (só com o aleatório desligado — com ele ligado, a ordem é sorteada).
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun QueueSheet(
    queue: List<QueueEntry>,
    shuffle: Boolean,
    onDismiss: () -> Unit,
    onPlay: (index: Int) -> Unit,
    onRemove: (index: Int) -> Unit,
    onMove: (from: Int, to: Int) -> Unit,
    onMore: (Song) -> Unit,
) {
    var items by remember { mutableStateOf(queue) }
    LaunchedEffect(queue) { items = queue }
    val listState = rememberLazyListState()
    val reorder = rememberReorderableLazyListState(listState) { from, to ->
        val fromEntry = items.getOrNull(from.index) ?: return@rememberReorderableLazyListState
        val toEntry = items.getOrNull(to.index) ?: return@rememberReorderableLazyListState
        items = items.toMutableList().apply { add(to.index, removeAt(from.index)) }
        onMove(fromEntry.index, toEntry.index)
    }
    // Abre já mostrando a música atual.
    LaunchedEffect(Unit) {
        val current = queue.indexOfFirst { it.isCurrent }
        if (current > 0) listState.scrollToItem((current - 1).coerceAtLeast(0))
    }

    ModalBottomSheet(
        onDismissRequest = onDismiss,
        sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true),
        containerColor = SurfaceColor,
    ) {
        Column(Modifier.fillMaxHeight(0.85f)) {
            Text("A seguir", color = Color.White, fontSize = 20.sp, fontWeight = FontWeight.Bold, modifier = Modifier.padding(horizontal = 20.dp))
            Text(
                describeCount(items.size) + if (shuffle) " · aleatório ligado (desligue para reordenar)" else " · segure o ☰ para reordenar",
                color = SecondaryText,
                fontSize = 13.sp,
                modifier = Modifier.padding(start = 20.dp, end = 20.dp, top = 2.dp, bottom = 8.dp),
            )
            LazyColumn(state = listState, contentPadding = PaddingValues(bottom = 24.dp)) {
                items(items, key = { it.song.id }) { entry ->
                    ReorderableItem(reorder, key = entry.song.id, enabled = !shuffle) { isDragging ->
                        SongRow(
                            song = entry.song,
                            isCurrent = entry.isCurrent,
                            onClick = { onPlay(entry.index) },
                            onMore = { onMore(entry.song) },
                            modifier = Modifier.background(if (isDragging) Color(0xFF2A2B31) else Color.Transparent, RoundedCornerShape(8.dp)),
                            trailing = {
                                if (!entry.isCurrent) {
                                    IconButton(onClick = { onRemove(entry.index) }) {
                                        Icon(AppIcons.Close, contentDescription = "Tirar da fila", tint = SecondaryText)
                                    }
                                }
                                if (!shuffle) {
                                    IconButton(onClick = {}, modifier = Modifier.draggableHandle()) {
                                        Icon(AppIcons.DragHandle, contentDescription = "Segure para mover", tint = SecondaryText)
                                    }
                                }
                            },
                        )
                    }
                }
            }
        }
    }
}
