package com.musicplayer.app.ui

import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutVertically
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.NavigationBarItemDefaults
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.repeatOnLifecycle
import com.musicplayer.app.data.Playlist
import com.musicplayer.app.data.Song
import com.musicplayer.app.update.UpdateState
import kotlinx.coroutines.delay

/** Menu aberto para uma música (e de qual playlist, se veio de uma). */
private data class SongMenu(val song: Song, val playlistId: String?)

/** Diálogos possíveis (um de cada vez). */
private sealed interface Dialog {
    data class PickPlaylist(val song: Song) : Dialog
    data class NewPlaylist(val song: Song?) : Dialog
    data class Rename(val playlist: Playlist) : Dialog
    data class Delete(val playlist: Playlist) : Dialog
}

@Composable
fun MusicApp(vm: PlayerViewModel, onRequestPermission: () -> Unit) {
    val songs by vm.songs.collectAsStateWithLifecycle()
    val visible by vm.visibleSongs.collectAsStateWithLifecycle()
    val query by vm.query.collectAsStateWithLifecycle()
    val hasPermission by vm.hasPermission.collectAsStateWithLifecycle()
    val ui by vm.ui.collectAsStateWithLifecycle()
    val position by vm.positionMs.collectAsStateWithLifecycle()
    val cover by vm.cover.collectAsStateWithLifecycle()
    val coverColor by vm.coverColor.collectAsStateWithLifecycle()
    val playlists by vm.playlists.collectAsStateWithLifecycle()
    val queue by vm.queue.collectAsStateWithLifecycle()
    val eq by vm.eq.collectAsStateWithLifecycle()
    var showEq by rememberSaveable { mutableStateOf(false) }
    val downloads by vm.downloads.collectAsStateWithLifecycle()
    val toolStatus by vm.downloadToolStatus.collectAsStateWithLifecycle()
    val downloadLink by vm.downloadLink.collectAsStateWithLifecycle()
    val downloadTarget by vm.downloadTarget.collectAsStateWithLifecycle()
    val readingLink by vm.readingLink.collectAsStateWithLifecycle()
    val openDownloads by vm.openDownloads.collectAsStateWithLifecycle()
    val update by vm.update.collectAsStateWithLifecycle()
    val updatePrompt by vm.updatePrompt.collectAsStateWithLifecycle()

    var tab by rememberSaveable { mutableIntStateOf(0) }            // 0 = Músicas, 1 = Playlists
    var openPlaylistId by rememberSaveable { mutableStateOf<String?>(null) }
    var expanded by rememberSaveable { mutableStateOf(false) }      // tela "Tocando agora"
    var showQueue by rememberSaveable { mutableStateOf(false) }
    var songMenu by remember { mutableStateOf<SongMenu?>(null) }
    var dialog by remember { mutableStateOf<Dialog?>(null) }
    val snackbar = remember { SnackbarHostState() }

    LaunchedEffect(Unit) { vm.messages.collect { snackbar.currentSnackbarData?.dismiss(); snackbar.showSnackbar(it) } }

    // Chegou um link pelo "Compartilhar" (ou tocou na notificação de downloads): vai para a aba Downloads.
    LaunchedEffect(openDownloads) {
        if (openDownloads) {
            tab = 2
            expanded = false
            vm.openDownloads.value = false
        }
    }

    // Atualiza a barra de tempo só enquanto o app está visível e tocando:
    // com a tela desligada não roda nada aqui (economia de bateria).
    val lifecycle = LocalLifecycleOwner.current.lifecycle
    LaunchedEffect(lifecycle, ui.isPlaying) {
        if (!ui.isPlaying) return@LaunchedEffect
        lifecycle.repeatOnLifecycle(Lifecycle.State.STARTED) {
            while (true) {
                vm.tickPosition()
                delay(500)
            }
        }
    }

    val openPlaylist = openPlaylistId?.let { id -> playlists.firstOrNull { it.id == id } }
    // Músicas de cada playlist (recalcula quando a biblioteca ou as playlists mudam).
    val playlistSongs = remember(playlists, songs) { playlists.associate { it.id to vm.songsOf(it) } }

    MaterialTheme(colorScheme = darkColorScheme(primary = Color.White, background = AppBackground, surface = AppBackground)) {
        Box(Modifier.fillMaxSize().background(AppBackground)) {
            Column(Modifier.fillMaxSize()) {
                Box(Modifier.weight(1f)) {
                    when {
                        tab == 2 -> DownloadsScreen(
                            link = downloadLink,
                            onLinkChange = { vm.downloadLink.value = it },
                            target = downloadTarget,
                            onTargetChange = { vm.downloadTarget.value = it },
                            playlists = playlists,
                            busy = readingLink,
                            toolStatus = toolStatus,
                            jobs = downloads,
                            onDownload = vm::startDownload,
                            onCancel = vm::cancelDownload,
                            onRetry = vm::retryDownload,
                            onClearFinished = vm::clearFinishedDownloads,
                            onCancelAll = vm::cancelAllDownloads,
                            onUpdateYtDlp = vm::updateYtDlp,
                            appVersion = vm.appVersion,
                            checkingUpdate = update is UpdateState.Checking,
                            onCheckUpdate = vm::checkUpdateNow,
                        )
                        tab == 0 -> LibraryScreen(
                            songs = visible,
                            totalCount = songs.size,
                            query = query,
                            onQueryChange = { vm.query.value = it },
                            currentId = ui.current?.id,
                            hasPermission = hasPermission,
                            onRequestPermission = onRequestPermission,
                            onPlay = vm::playFrom,
                            onMore = { songMenu = SongMenu(it, null) },
                        )
                        openPlaylist != null -> PlaylistDetailScreen(
                            playlist = openPlaylist,
                            songs = playlistSongs[openPlaylist.id].orEmpty(),
                            currentId = ui.current?.id,
                            onBack = { openPlaylistId = null },
                            onPlay = { shuffle, start -> vm.playPlaylist(openPlaylist, shuffle, start) },
                            onMore = { songMenu = SongMenu(it, openPlaylist.id) },
                            onMove = { from, to -> vm.movePlaylistSong(openPlaylist.id, from, to) },
                            onRename = { dialog = Dialog.Rename(openPlaylist) },
                            onDelete = { dialog = Dialog.Delete(openPlaylist) },
                        )
                        else -> PlaylistsScreen(
                            playlists = playlists,
                            songsOf = { p -> playlistSongs[p.id].orEmpty() },
                            onOpen = { openPlaylistId = it.id },
                            onNew = { dialog = Dialog.NewPlaylist(null) },
                            onRename = { dialog = Dialog.Rename(it) },
                            onDelete = { dialog = Dialog.Delete(it) },
                        )
                    }
                    SnackbarHost(snackbar, Modifier.align(Alignment.BottomCenter).padding(8.dp))
                }
                MiniPlayer(
                    ui = ui,
                    positionMs = position,
                    onOpen = { expanded = true },
                    onTogglePlay = vm::togglePlay,
                    onNext = vm::next,
                )
                NavigationBar(containerColor = SurfaceColor, modifier = Modifier.navigationBarsPadding()) {
                    val itemColors = NavigationBarItemDefaults.colors(
                        selectedIconColor = Color.White,
                        selectedTextColor = Color.White,
                        indicatorColor = Color(0x33FFFFFF),
                        unselectedIconColor = SecondaryText,
                        unselectedTextColor = SecondaryText,
                    )
                    NavigationBarItem(
                        selected = tab == 0,
                        onClick = { tab = 0 },
                        icon = { Icon(AppIcons.MusicNote, contentDescription = null) },
                        label = { Text("Músicas") },
                        colors = itemColors,
                    )
                    NavigationBarItem(
                        selected = tab == 1,
                        onClick = { if (tab == 1) openPlaylistId = null else tab = 1 },
                        icon = { Icon(AppIcons.QueueMusic, contentDescription = null) },
                        label = { Text("Playlists") },
                        colors = itemColors,
                    )
                    NavigationBarItem(
                        selected = tab == 2,
                        onClick = { tab = 2 },
                        icon = { Icon(AppIcons.Download, contentDescription = null) },
                        label = {
                            val active = downloads.count { it.isActive || it.state == com.musicplayer.app.download.DlState.Queued }
                            Text(if (active > 0) "Downloads ($active)" else "Downloads")
                        },
                        colors = itemColors,
                    )
                }
            }

            AnimatedVisibility(
                visible = expanded && ui.hasMedia,
                enter = slideInVertically { it } + fadeIn(),
                exit = slideOutVertically { it } + fadeOut(),
            ) {
                NowPlayingScreen(
                    ui = ui,
                    positionMs = position,
                    cover = cover,
                    coverColor = coverColor,
                    onClose = { expanded = false },
                    onTogglePlay = vm::togglePlay,
                    onNext = vm::next,
                    onPrevious = vm::previous,
                    onSeek = vm::seekTo,
                    onShuffle = vm::toggleShuffle,
                    onRepeat = vm::cycleRepeat,
                    onOpenQueue = { showQueue = true },
                    eqActive = eq.isActive,
                    onOpenEq = { showEq = true },
                )
            }
        }

        if (showQueue && expanded) {
            QueueSheet(
                queue = queue,
                shuffle = ui.shuffle,
                onDismiss = { showQueue = false },
                onPlay = vm::playQueueItem,
                onRemove = vm::removeFromQueue,
                onMove = vm::moveQueueItem,
                onMore = { songMenu = SongMenu(it, null) },
            )
        }

        if (showEq && expanded) {
            EqualizerSheet(
                state = eq,
                onDismiss = { showEq = false },
                onEnabled = vm::setEqEnabled,
                onPreset = vm::applyEqPreset,
                onGain = vm::setEqGain,
                onPrecise = vm::setEqPrecise,
            )
        }

        songMenu?.let { menu ->
            val fromPlaylist = menu.playlistId?.let { id -> playlists.firstOrNull { it.id == id } }
            SongActionsSheet(
                song = menu.song,
                playlist = fromPlaylist,
                onDismiss = { songMenu = null },
                onPlayNext = { vm.playNext(menu.song) },
                onAddToQueue = { vm.addToQueue(menu.song) },
                onAddToPlaylist = { dialog = Dialog.PickPlaylist(menu.song) },
                onRemoveFromPlaylist = { fromPlaylist?.let { vm.removeFromPlaylist(it.id, menu.song) } },
            )
        }

        when (val d = dialog) {
            is Dialog.PickPlaylist -> PlaylistPickerDialog(
                playlists = playlists,
                onDismiss = { dialog = null },
                onPick = { vm.addToPlaylist(it.id, d.song); dialog = null },
                onNew = { dialog = Dialog.NewPlaylist(d.song) },
            )
            is Dialog.NewPlaylist -> NameDialog(
                title = "Nova playlist",
                initial = vm.suggestPlaylistName(),
                confirmLabel = "Criar",
                onDismiss = { dialog = null },
                onConfirm = { name ->
                    val created = vm.createPlaylist(name, listOfNotNull(d.song))
                    dialog = null
                    if (d.song == null) { tab = 1; openPlaylistId = created.id }
                },
            )
            is Dialog.Rename -> NameDialog(
                title = "Renomear playlist",
                initial = d.playlist.name,
                confirmLabel = "Salvar",
                onDismiss = { dialog = null },
                onConfirm = { vm.renamePlaylist(d.playlist.id, it); dialog = null },
            )
            is Dialog.Delete -> ConfirmDialog(
                title = "Excluir playlist",
                text = "Excluir \"${d.playlist.name}\"? As músicas continuam no celular.",
                confirmLabel = "Excluir",
                onDismiss = { dialog = null },
                onConfirm = {
                    vm.deletePlaylist(d.playlist.id)
                    if (openPlaylistId == d.playlist.id) openPlaylistId = null
                    dialog = null
                },
            )
            null -> Unit
        }

        // Versão nova do app (GitHub Releases).
        val showUpdate = updatePrompt && (update is UpdateState.Available || update is UpdateState.Downloading ||
            update is UpdateState.Ready || update is UpdateState.Failed)
        if (showUpdate) {
            UpdateDialog(update, vm.appVersion, onUpdate = vm::startUpdate, onLater = vm::postponeUpdate)
        }

        // Voltar: fecha o que estiver por cima, na ordem.
        BackHandler(enabled = expanded || openPlaylistId != null) {
            when {
                expanded -> expanded = false
                openPlaylistId != null -> openPlaylistId = null
            }
        }
    }
}
