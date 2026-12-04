package com.musicplayer.app.ui

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Button
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.musicplayer.app.data.Song

/** Lista de músicas do celular, com pesquisa. Tocar uma música faz a fila virar a lista visível. */
@Composable
fun LibraryScreen(
    songs: List<Song>,
    totalCount: Int,
    query: String,
    onQueryChange: (String) -> Unit,
    currentId: Long?,
    hasPermission: Boolean,
    onRequestPermission: () -> Unit,
    onPlay: (List<Song>, Int) -> Unit,
    onMore: (Song) -> Unit,
    selection: Set<Long>?,
    onSelect: (Song) -> Unit,
    modifier: Modifier = Modifier,
) {
    Column(modifier = modifier.fillMaxSize().statusBarsPadding()) {
        Row(
            modifier = Modifier.fillMaxWidth().padding(start = 20.dp, end = 20.dp, top = 16.dp),
            verticalAlignment = Alignment.Bottom,
        ) {
            Text("Músicas", fontSize = 28.sp, fontWeight = FontWeight.Bold, color = Color.White)
            Spacer(Modifier.width(10.dp))
            if (totalCount > 0) {
                Text("$totalCount", fontSize = 15.sp, color = SecondaryText, modifier = Modifier.padding(bottom = 4.dp))
            }
        }

        if (hasPermission && totalCount > 0) {
            OutlinedTextField(
                value = query,
                onValueChange = onQueryChange,
                singleLine = true,
                placeholder = { Text("Pesquisar título, artista ou álbum") },
                leadingIcon = { Icon(AppIcons.Search, contentDescription = null) },
                trailingIcon = {
                    if (query.isNotEmpty()) {
                        IconButton(onClick = { onQueryChange("") }) { Icon(AppIcons.Close, contentDescription = "Limpar") }
                    }
                },
                shape = RoundedCornerShape(24.dp),
                colors = OutlinedTextFieldDefaults.colors(
                    focusedContainerColor = SurfaceColor,
                    unfocusedContainerColor = SurfaceColor,
                    unfocusedBorderColor = Color.Transparent,
                    focusedBorderColor = Color(0x55FFFFFF),
                ),
                modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 12.dp),
            )
        }

        when {
            !hasPermission -> Message(
                title = "O app precisa ver suas músicas",
                text = "Permita o acesso a músicas e áudio para listar o que já está no celular.",
                action = "Permitir acesso",
                onAction = onRequestPermission,
            )
            totalCount == 0 -> Message(
                title = "Nenhuma música encontrada",
                text = "Coloque arquivos de música (MP3, FLAC, M4A…) no celular e eles aparecem aqui sozinhos.",
            )
            songs.isEmpty() -> Message(title = "Nada encontrado para \"$query\"", text = "")
            else -> LazyColumn(
                contentPadding = PaddingValues(bottom = 8.dp),
                modifier = Modifier.fillMaxSize(),
            ) {
                itemsIndexed(songs, key = { _, s -> s.id }) { index, song ->
                    SongRow(
                        song,
                        isCurrent = song.id == currentId,
                        onClick = { if (selection != null) onSelect(song) else onPlay(songs, index) },
                        onMore = { onMore(song) },
                        onLongClick = { onSelect(song) },
                        selected = selection?.let { song.id in it },
                    )
                }
            }
        }
    }
}

/**
 * Linha de música usada em todas as listas: tocar toca, segurar começa a seleção (ou abre o menu,
 * se a lista não tem seleção), e o "⋮" no fim abre o menu (como no YouTube Music).
 * [trailing] entra antes do "⋮". Com [selected] diferente de null a lista está no modo seleção:
 * aparece a marcação no lugar do "⋮".
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
fun SongRow(
    song: Song,
    isCurrent: Boolean,
    onClick: () -> Unit,
    onMore: () -> Unit,
    modifier: Modifier = Modifier,
    showDuration: Boolean = true,
    onLongClick: () -> Unit = onMore,
    selected: Boolean? = null,
    trailing: @Composable () -> Unit = {},
) {
    Row(
        modifier = modifier
            .fillMaxWidth()
            .background(if (selected == true) SelectedRow else Color.Transparent)
            .combinedClickable(onClick = onClick, onLongClick = onLongClick)
            .padding(start = 16.dp, end = 4.dp, top = 8.dp, bottom = 8.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        SongThumbnail(song, 52.dp)
        Column(modifier = Modifier.weight(1f).padding(horizontal = 14.dp)) {
            Text(
                song.title,
                color = if (isCurrent) Accent else Color.White,
                fontWeight = if (isCurrent) FontWeight.SemiBold else FontWeight.Normal,
                fontSize = 16.sp,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
            )
            Text(
                if (showDuration) "${song.artist} · ${formatTime(song.durationMs)}" else song.artist,
                color = SecondaryText,
                fontSize = 13.sp,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
            )
        }
        if (selected != null) {
            IconButton(onClick = onClick) {
                Icon(
                    if (selected) AppIcons.CheckCircle else AppIcons.Circle,
                    contentDescription = if (selected) "Marcada" else "Não marcada",
                    tint = if (selected) Color.White else SecondaryText,
                )
            }
        } else {
            trailing()
            IconButton(onClick = onMore) {
                Icon(AppIcons.MoreVert, contentDescription = "Mais opções", tint = SecondaryText)
            }
        }
    }
}

private val SelectedRow = Color(0x22FFFFFF)

@Composable
private fun Message(title: String, text: String, action: String? = null, onAction: () -> Unit = {}) {
    Box(Modifier.fillMaxSize().padding(32.dp), contentAlignment = Alignment.Center) {
        Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Text(title, color = Color.White, fontSize = 18.sp, fontWeight = FontWeight.SemiBold)
            if (text.isNotEmpty()) Text(text, color = SecondaryText, fontSize = 14.sp)
            if (action != null) Button(onClick = onAction, modifier = Modifier.padding(top = 8.dp)) { Text(action) }
        }
    }
}
