package com.musicplayer.app.ui

import android.graphics.Bitmap
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.basicMarquee
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.systemBarsPadding
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.foundation.layout.height
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.media3.common.Player

/**
 * Tela "Tocando agora" no estilo do YouTube Music: capa grande, fundo na cor da capa,
 * barra de tempo e botões grandes. Fecha com a seta, com o botão voltar ou arrastando para baixo.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun NowPlayingScreen(
    ui: PlayerUi,
    positionMs: Long,
    cover: Bitmap?,
    coverColor: Color,
    onClose: () -> Unit,
    onTogglePlay: () -> Unit,
    onNext: () -> Unit,
    onPrevious: () -> Unit,
    onSeek: (Long) -> Unit,
    onShuffle: () -> Unit,
    onRepeat: () -> Unit,
    onOpenQueue: () -> Unit,
    eqActive: Boolean,
    onOpenEq: () -> Unit,
) {
    val song = ui.current
    val top by animateColorAsState(coverColor, tween(700), label = "fundo")
    val middle = Color(top.red * 0.55f, top.green * 0.55f, top.blue * 0.55f)
    var dragged by remember { mutableFloatStateOf(0f) }

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(Brush.verticalGradient(listOf(top, middle, AppBackground)))
            .pointerInput(Unit) {
                // Arrastar para baixo fecha; para cima abre "A seguir" (como no YouTube Music).
                detectVerticalDragGestures(
                    onDragStart = { dragged = 0f },
                    onDragEnd = {
                        if (dragged > 180f) onClose()
                        else if (dragged < -180f) onOpenQueue()
                    },
                ) { _, dy -> dragged += dy }
            }
            .systemBarsPadding()
            .padding(horizontal = 24.dp),
    ) {
        Column(modifier = Modifier.fillMaxSize()) {
            Row(Modifier.fillMaxWidth().padding(top = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                IconButton(onClick = onClose) {
                    Icon(AppIcons.ChevronDown, contentDescription = "Fechar", tint = Color.White, modifier = Modifier.size(32.dp))
                }
                Spacer(Modifier.weight(1f))
                // Equalizador: aceso quando está mexendo no som.
                IconButton(onClick = onOpenEq) {
                    Icon(
                        AppIcons.Equalizer,
                        contentDescription = "Equalizador",
                        tint = Color.White,
                        modifier = Modifier.size(26.dp).alpha(if (eqActive) 1f else 0.55f),
                    )
                }
            }

            Spacer(Modifier.weight(0.6f))
            CoverBox(
                cover,
                Modifier.fillMaxWidth().aspectRatio(1f).shadow(18.dp, RoundedCornerShape(12.dp)),
                corner = 12.dp,
            )
            Spacer(Modifier.weight(0.5f))

            Text(
                song?.title ?: "Nada tocando",
                color = Color.White,
                fontSize = 24.sp,
                fontWeight = FontWeight.Bold,
                maxLines = 1,
                modifier = Modifier.fillMaxWidth().basicMarquee(),
            )
            Text(
                song?.artist ?: "",
                color = SecondaryText,
                fontSize = 16.sp,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
                modifier = Modifier.padding(top = 4.dp),
            )

            // Barra de tempo: enquanto o dedo arrasta, só a barra anda; o pulo acontece ao soltar.
            var dragValue by remember { mutableStateOf<Float?>(null) }
            val sliderColors = SliderDefaults.colors(
                thumbColor = Color.White,
                activeTrackColor = Color.White,
                inactiveTrackColor = Color(0x40FFFFFF),
                disabledActiveTrackColor = Color(0x80FFFFFF),
                disabledInactiveTrackColor = Color(0x30FFFFFF),
            )
            val duration = ui.durationMs.coerceAtLeast(1).toFloat()
            Slider(
                value = (dragValue ?: positionMs.toFloat()).coerceIn(0f, duration),
                onValueChange = { dragValue = it },
                onValueChangeFinished = {
                    dragValue?.let { onSeek(it.toLong()) }
                    dragValue = null
                },
                valueRange = 0f..duration,
                enabled = song != null,
                colors = sliderColors,
                // Barra fina com uma bolinha, como no YouTube Music (o padrão novo do Android é grosso).
                thumb = { Box(Modifier.size(14.dp).clip(CircleShape).background(Color.White)) },
                track = { state ->
                    SliderDefaults.Track(
                        sliderState = state,
                        modifier = Modifier.height(4.dp),
                        colors = sliderColors,
                        enabled = song != null,
                        thumbTrackGapSize = 0.dp,
                        drawStopIndicator = null,
                    )
                },
                modifier = Modifier.padding(top = 16.dp),
            )
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                Text(formatTime((dragValue ?: positionMs.toFloat()).toLong()), color = SecondaryText, fontSize = 13.sp)
                Text(formatTime(ui.durationMs), color = SecondaryText, fontSize = 13.sp)
            }

            Row(
                modifier = Modifier.fillMaxWidth().padding(top = 16.dp),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically,
            ) {
                ToggleIcon(AppIcons.Shuffle, active = ui.shuffle, description = "Ordem aleatória", onClick = onShuffle)
                IconButton(onClick = onPrevious, modifier = Modifier.size(56.dp)) {
                    Icon(AppIcons.Previous, contentDescription = "Anterior", tint = Color.White, modifier = Modifier.size(36.dp))
                }
                Box(
                    modifier = Modifier.size(76.dp).clip(CircleShape).background(Color.White).clickable(onClick = onTogglePlay),
                    contentAlignment = Alignment.Center,
                ) {
                    Icon(
                        if (ui.isPlaying) AppIcons.Pause else AppIcons.Play,
                        contentDescription = if (ui.isPlaying) "Pausar" else "Tocar",
                        tint = Color(0xFF121212),
                        modifier = Modifier.size(40.dp),
                    )
                }
                IconButton(onClick = onNext, modifier = Modifier.size(56.dp)) {
                    Icon(AppIcons.Next, contentDescription = "Próxima", tint = Color.White, modifier = Modifier.size(36.dp))
                }
                ToggleIcon(
                    if (ui.repeatMode == Player.REPEAT_MODE_ONE) AppIcons.RepeatOne else AppIcons.Repeat,
                    active = ui.repeatMode != Player.REPEAT_MODE_OFF,
                    description = "Repetir",
                    onClick = onRepeat,
                )
            }
            Spacer(Modifier.weight(0.7f))
            TextButton(onClick = onOpenQueue, modifier = Modifier.align(Alignment.CenterHorizontally).padding(bottom = 8.dp)) {
                Icon(AppIcons.QueueMusic, contentDescription = null, tint = Color.White, modifier = Modifier.size(20.dp))
                Text("  A SEGUIR", color = Color.White, fontWeight = FontWeight.SemiBold, letterSpacing = 1.sp)
            }
        }
    }
}

/** Aleatório/repetir: apagados quando desligados; brancos com um ponto embaixo quando ligados. */
@Composable
private fun ToggleIcon(icon: ImageVector, active: Boolean, description: String, onClick: () -> Unit) {
    IconButton(onClick = onClick, modifier = Modifier.size(52.dp)) {
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Icon(icon, contentDescription = description, tint = Color.White, modifier = Modifier.size(26.dp).alpha(if (active) 1f else 0.55f))
            Box(
                Modifier.padding(top = 3.dp).size(4.dp).clip(CircleShape)
                    .background(if (active) Color.White else Color.Transparent),
            )
        }
    }
}
