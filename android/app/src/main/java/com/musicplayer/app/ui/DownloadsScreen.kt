package com.musicplayer.app.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.musicplayer.app.data.Playlist
import com.musicplayer.app.download.DlState
import com.musicplayer.app.download.DownloadJob
import com.musicplayer.app.download.DownloadTarget
import com.musicplayer.app.download.MediaPublisher

/** Aba Downloads: colar/compartilhar um link do YouTube ou do Spotify e baixar. */
@Suppress("DEPRECATION") // LocalClipboardManager: o substituto novo é assíncrono e mais complicado para um simples "colar"
@Composable
fun DownloadsScreen(
    link: String,
    onLinkChange: (String) -> Unit,
    target: DownloadTarget,
    onTargetChange: (DownloadTarget) -> Unit,
    playlists: List<Playlist>,
    busy: Boolean,
    toolStatus: String,
    jobs: List<DownloadJob>,
    onDownload: () -> Unit,
    onCancel: (String) -> Unit,
    onRetry: (String) -> Unit,
    onClearFinished: () -> Unit,
    onCancelAll: () -> Unit,
    onUpdateYtDlp: () -> Unit,
    appVersion: String,
    checkingUpdate: Boolean,
    onCheckUpdate: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val clipboard = LocalClipboardManager.current
    var playlistMenu by remember { mutableStateOf(false) }

    LazyColumn(modifier.fillMaxSize().statusBarsPadding(), contentPadding = PaddingValues(bottom = 16.dp)) {
        item {
            Column(Modifier.padding(horizontal = 20.dp)) {
                Text("Downloads", fontSize = 28.sp, fontWeight = FontWeight.Bold, color = Color.White, modifier = Modifier.padding(top = 16.dp))
                Text(
                    "YouTube: música ou playlist. Spotify: playlist, álbum ou música (procurada no YouTube). " +
                        "Também dá para usar o botão Compartilhar do YouTube/Spotify → Music Player.",
                    color = SecondaryText, fontSize = 13.sp, modifier = Modifier.padding(top = 4.dp),
                )

                OutlinedTextField(
                    value = link,
                    onValueChange = onLinkChange,
                    singleLine = true,
                    placeholder = { Text("Cole um link do YouTube ou do Spotify") },
                    trailingIcon = {
                        if (link.isEmpty()) {
                            TextButton(onClick = { clipboard.getText()?.text?.let(onLinkChange) }) { Text("Colar") }
                        } else {
                            IconButton(onClick = { onLinkChange("") }) { Icon(AppIcons.Close, contentDescription = "Limpar") }
                        }
                    },
                    shape = RoundedCornerShape(16.dp),
                    colors = OutlinedTextFieldDefaults.colors(focusedContainerColor = SurfaceColor, unfocusedContainerColor = SurfaceColor),
                    modifier = Modifier.fillMaxWidth().padding(top = 16.dp),
                )

                Text("Salvar em", color = SecondaryText, fontSize = 13.sp, modifier = Modifier.padding(top = 12.dp, bottom = 4.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                    val chipColors = FilterChipDefaults.filterChipColors(
                        selectedContainerColor = Color.White, selectedLabelColor = Color(0xFF121212), labelColor = Color.White,
                    )
                    FilterChip(target == DownloadTarget.NewFromLink, { onTargetChange(DownloadTarget.NewFromLink) }, { Text("Nova playlist") }, colors = chipColors)
                    FilterChip(target == DownloadTarget.LibraryOnly, { onTargetChange(DownloadTarget.LibraryOnly) }, { Text("Só biblioteca") }, colors = chipColors)
                    Box {
                        FilterChip(
                            selected = target is DownloadTarget.Existing,
                            onClick = { playlistMenu = true },
                            label = {
                                Text(
                                    (target as? DownloadTarget.Existing)?.name ?: "Playlist…",
                                    maxLines = 1, overflow = TextOverflow.Ellipsis,
                                )
                            },
                            colors = chipColors,
                        )
                        DropdownMenu(playlistMenu, onDismissRequest = { playlistMenu = false }, containerColor = SurfaceColor) {
                            if (playlists.isEmpty()) DropdownMenuItem(text = { Text("Nenhuma playlist ainda") }, onClick = { playlistMenu = false })
                            playlists.forEach { p ->
                                DropdownMenuItem(text = { Text(p.name) }, onClick = { onTargetChange(DownloadTarget.Existing(p.id, p.name)); playlistMenu = false })
                            }
                        }
                    }
                }
                Text(
                    when (target) {
                        DownloadTarget.NewFromLink -> "Playlist ou álbum vira uma playlist nova com o mesmo nome; uma música só vai para a biblioteca."
                        DownloadTarget.LibraryOnly -> "As músicas entram só na biblioteca."
                        is DownloadTarget.Existing -> "As músicas entram na biblioteca e na playlist \"${target.name}\"."
                    },
                    color = SecondaryText, fontSize = 12.sp, modifier = Modifier.padding(top = 4.dp),
                )

                Button(
                    onClick = onDownload,
                    enabled = link.isNotBlank() && !busy,
                    colors = ButtonDefaults.buttonColors(containerColor = Color.White, contentColor = Color(0xFF121212)),
                    modifier = Modifier.fillMaxWidth().padding(top = 12.dp),
                ) { Text(if (busy) "Lendo o link…" else "Baixar") }

                if (toolStatus.isNotEmpty()) {
                    Text(toolStatus, color = Color.White, fontSize = 13.sp, modifier = Modifier.padding(top = 8.dp))
                    LinearProgressIndicator(Modifier.fillMaxWidth().padding(top = 4.dp), color = Color.White, trackColor = Color(0x33FFFFFF))
                }
                Text(
                    "Salvas em Música/${MediaPublisher.FOLDER}, cada playlist na sua pasta. Baixe só o que você tem direito de baixar: os termos do YouTube não permitem baixar conteúdo protegido sem autorização.",
                    color = SecondaryText, fontSize = 12.sp, modifier = Modifier.padding(top = 8.dp),
                )

                Row(Modifier.fillMaxWidth().padding(top = 16.dp), verticalAlignment = Alignment.CenterVertically) {
                    Text("Fila", color = Color.White, fontSize = 18.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f))
                    if (jobs.any { it.canCancel }) TextButton(onClick = onCancelAll) { Text("Cancelar todos") }
                    if (jobs.any { it.state == DlState.Done || it.state == DlState.Canceled }) TextButton(onClick = onClearFinished) { Text("Limpar") }
                }
                if (jobs.isEmpty()) {
                    Text("Nenhum download ainda.", color = SecondaryText, fontSize = 14.sp, modifier = Modifier.padding(vertical = 8.dp))
                    TextButton(onClick = onUpdateYtDlp, modifier = Modifier.padding(top = 8.dp)) { Text("Atualizar yt-dlp") }
                }
            }
        }

        items(jobs.asReversed(), key = { it.id }) { job ->
            Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp, top = 6.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text(job.title, color = Color.White, fontSize = 15.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    Text(
                        job.statusText,
                        color = if (job.state == DlState.Failed) Accent else SecondaryText,
                        fontSize = 12.sp, maxLines = 2, overflow = TextOverflow.Ellipsis,
                    )
                    if (job.isActive) {
                        val indeterminate = job.state != DlState.Downloading || job.progress <= 0f
                        if (indeterminate) {
                            LinearProgressIndicator(Modifier.fillMaxWidth().padding(top = 4.dp), color = Color.White, trackColor = Color(0x33FFFFFF))
                        } else {
                            LinearProgressIndicator(
                                progress = { job.progress / 100f },
                                modifier = Modifier.fillMaxWidth().padding(top = 4.dp),
                                color = Color.White, trackColor = Color(0x33FFFFFF),
                            )
                        }
                    }
                }
                if (job.canRetry) IconButton(onClick = { onRetry(job.id) }) { Icon(AppIcons.Repeat, contentDescription = "Tentar de novo", tint = Color.White) }
                if (job.canCancel) IconButton(onClick = { onCancel(job.id) }) { Icon(AppIcons.Close, contentDescription = "Cancelar", tint = SecondaryText) }
            }
        }

        if (jobs.isNotEmpty()) {
            item {
                TextButton(onClick = onUpdateYtDlp, modifier = Modifier.padding(horizontal = 12.dp, vertical = 8.dp)) {
                    Text("Atualizar yt-dlp (se os downloads do YouTube começarem a falhar)")
                }
            }
        }

        // Versão do app e "procurar atualização" (o app também procura sozinho ao abrir).
        item {
            Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp, top = 8.dp), verticalAlignment = Alignment.CenterVertically) {
                Text("Music Player $appVersion", color = SecondaryText, fontSize = 13.sp, modifier = Modifier.weight(1f))
                TextButton(onClick = onCheckUpdate, enabled = !checkingUpdate) {
                    Text(if (checkingUpdate) "Procurando…" else "Procurar atualização")
                }
            }
        }
    }
}
