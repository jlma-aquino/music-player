package com.musicplayer.app.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.musicplayer.app.data.Playlist
import com.musicplayer.app.data.Song
import sh.calvin.reorderable.ReorderableItem
import sh.calvin.reorderable.rememberReorderableLazyListState

/** Lista das playlists. */
@Composable
fun PlaylistsScreen(
    playlists: List<Playlist>,
    songsOf: (Playlist) -> List<Song>,
    onOpen: (Playlist) -> Unit,
    onNew: () -> Unit,
    onRename: (Playlist) -> Unit,
    onDelete: (Playlist) -> Unit,
    modifier: Modifier = Modifier,
) {
    Column(modifier.fillMaxSize().statusBarsPadding()) {
        Row(
            Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp, top = 16.dp, bottom = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Text("Playlists", fontSize = 28.sp, fontWeight = FontWeight.Bold, color = Color.White, modifier = Modifier.weight(1f))
            IconButton(onClick = onNew) { Icon(AppIcons.Add, contentDescription = "Nova playlist", tint = Color.White) }
        }

        if (playlists.isEmpty()) {
            Box(Modifier.fillMaxSize().padding(32.dp), contentAlignment = Alignment.Center) {
                Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text("Nenhuma playlist ainda", color = Color.White, fontSize = 18.sp, fontWeight = FontWeight.SemiBold)
                    Text(
                        "Crie uma aqui, ou toque no ⋮ de uma música e escolha \"Adicionar à playlist\".",
                        color = SecondaryText,
                        fontSize = 14.sp,
                    )
                    Button(onClick = onNew, modifier = Modifier.padding(top = 8.dp)) { Text("Criar playlist") }
                }
            }
            return
        }

        LazyColumn(contentPadding = PaddingValues(bottom = 8.dp)) {
            items(playlists, key = { it.id }) { p ->
                val songs = songsOf(p)
                var menu by remember { mutableStateOf(false) }
                Row(
                    Modifier.fillMaxWidth().clickable { onOpen(p) }.padding(start = 16.dp, end = 4.dp, top = 8.dp, bottom = 8.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    SongThumbnail(songs.firstOrNull(), 56.dp)
                    Column(Modifier.weight(1f).padding(horizontal = 14.dp)) {
                        Text(p.name, color = Color.White, fontSize = 16.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        Text(describeCount(songs.size), color = SecondaryText, fontSize = 13.sp)
                    }
                    Box {
                        IconButton(onClick = { menu = true }) {
                            Icon(AppIcons.MoreVert, contentDescription = "Mais opções", tint = SecondaryText)
                        }
                        PlaylistMenu(menu, onDismiss = { menu = false }, onRename = { onRename(p) }, onDelete = { onDelete(p) })
                    }
                }
            }
        }
    }
}

/** Página de uma playlist: tocar, aleatório, reordenar segurando o ☰, menu de cada música. */
@Composable
fun PlaylistDetailScreen(
    playlist: Playlist,
    songs: List<Song>,
    currentId: Long?,
    onBack: () -> Unit,
    onPlay: (shuffle: Boolean, startIndex: Int) -> Unit,
    onMore: (Song) -> Unit,
    onMove: (fromSongId: Long, toSongId: Long) -> Unit,
    onRename: () -> Unit,
    onDelete: () -> Unit,
    selection: Set<Long>?,
    onSelect: (Song) -> Unit,
    modifier: Modifier = Modifier,
) {
    // Cópia local para o arraste ficar fluido; a cada movimento também grava na playlist.
    var items by remember(playlist.id) { mutableStateOf(songs) }
    LaunchedEffect(songs) { items = songs }
    val listState = rememberLazyListState()
    val reorder = rememberReorderableLazyListState(listState) { from, to ->
        val fromSong = items.getOrNull(from.index - HEADER_ITEMS) ?: return@rememberReorderableLazyListState
        val toSong = items.getOrNull(to.index - HEADER_ITEMS) ?: return@rememberReorderableLazyListState
        items = items.toMutableList().apply { add(to.index - HEADER_ITEMS, removeAt(from.index - HEADER_ITEMS)) }
        onMove(fromSong.id, toSong.id)
    }
    var menu by remember { mutableStateOf(false) }

    Column(modifier.fillMaxSize().statusBarsPadding()) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 4.dp, vertical = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            IconButton(onClick = onBack) { Icon(AppIcons.Back, contentDescription = "Voltar", tint = Color.White) }
            Spacer(Modifier.weight(1f))
            Box {
                IconButton(onClick = { menu = true }) { Icon(AppIcons.MoreVert, contentDescription = "Mais opções", tint = Color.White) }
                PlaylistMenu(menu, onDismiss = { menu = false }, onRename = onRename, onDelete = onDelete)
            }
        }

        LazyColumn(state = listState, contentPadding = PaddingValues(bottom = 8.dp), modifier = Modifier.fillMaxSize()) {
            item(key = "header") {
                Column(Modifier.padding(horizontal = 20.dp)) {
                    Text(playlist.name, color = Color.White, fontSize = 28.sp, fontWeight = FontWeight.Bold, maxLines = 2, overflow = TextOverflow.Ellipsis)
                    Text(
                        describeCount(items.size) + if (items.isNotEmpty()) " · " + formatTime(items.sumOf { it.durationMs }) else "",
                        color = SecondaryText,
                        fontSize = 14.sp,
                        modifier = Modifier.padding(top = 4.dp),
                    )
                    Row(Modifier.padding(vertical = 16.dp), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                        Button(
                            onClick = { onPlay(false, -1) },
                            enabled = items.isNotEmpty(),
                            colors = ButtonDefaults.buttonColors(containerColor = Color.White, contentColor = Color(0xFF121212)),
                        ) {
                            Icon(AppIcons.Play, contentDescription = null, modifier = Modifier.size(20.dp))
                            Spacer(Modifier.width(6.dp))
                            Text("Tocar")
                        }
                        OutlinedButton(onClick = { onPlay(true, -1) }, enabled = items.isNotEmpty()) {
                            Icon(AppIcons.Shuffle, contentDescription = null, tint = Color.White, modifier = Modifier.size(20.dp))
                            Spacer(Modifier.width(6.dp))
                            Text("Aleatório", color = Color.White)
                        }
                    }
                }
            }
            if (items.isEmpty()) {
                item(key = "empty") {
                    Text(
                        "Playlist vazia. Toque no ⋮ de uma música (em Músicas) e escolha \"Adicionar à playlist\".",
                        color = SecondaryText,
                        fontSize = 14.sp,
                        modifier = Modifier.padding(20.dp),
                    )
                }
            }
            items(items, key = { it.id }) { song ->
                ReorderableItem(reorder, key = song.id) { isDragging ->
                    SongRow(
                        song = song,
                        isCurrent = song.id == currentId,
                        onClick = { if (selection != null) onSelect(song) else onPlay(false, items.indexOf(song)) },
                        onMore = { onMore(song) },
                        onLongClick = { onSelect(song) },
                        selected = selection?.let { song.id in it },
                        modifier = Modifier.background(if (isDragging) Color(0xFF2A2B31) else Color.Transparent, RoundedCornerShape(8.dp)),
                        trailing = {
                            IconButton(onClick = {}, modifier = Modifier.draggableHandle()) {
                                Icon(AppIcons.DragHandle, contentDescription = "Segure para mover", tint = SecondaryText)
                            }
                        },
                    )
                }
            }
        }
    }
}

@Composable
private fun PlaylistMenu(expanded: Boolean, onDismiss: () -> Unit, onRename: () -> Unit, onDelete: () -> Unit) {
    DropdownMenu(expanded = expanded, onDismissRequest = onDismiss, containerColor = SurfaceColor) {
        DropdownMenuItem(
            text = { Text("Renomear") },
            leadingIcon = { Icon(AppIcons.Edit, contentDescription = null) },
            onClick = { onDismiss(); onRename() },
        )
        DropdownMenuItem(
            text = { Text("Excluir") },
            leadingIcon = { Icon(AppIcons.Delete, contentDescription = null) },
            onClick = { onDismiss(); onDelete() },
        )
    }
}

/** Itens antes das músicas na lista (o cabeçalho), para converter as posições do arraste. */
private const val HEADER_ITEMS = 1
