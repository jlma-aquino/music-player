package com.musicplayer.app.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.musicplayer.app.playback.EqDsp
import com.musicplayer.app.playback.EqSettings
import com.musicplayer.app.playback.EqState

/** Painel do equalizador (mesmas bandas e predefinições do PC). */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun EqualizerSheet(
    state: EqState,
    onDismiss: () -> Unit,
    onEnabled: (Boolean) -> Unit,
    onPreset: (String) -> Unit,
    onGain: (band: Int, db: Float) -> Unit,
    onPrecise: (Boolean) -> Unit,
) {
    ModalBottomSheet(
        onDismissRequest = onDismiss,
        sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true),
        sheetGesturesEnabled = false, // arrastar as barras não pode fechar o painel
        containerColor = SurfaceColor,
    ) {
        Column(Modifier.navigationBarsPadding().padding(bottom = 16.dp)) {
            Row(Modifier.fillMaxWidth().padding(horizontal = 20.dp), verticalAlignment = Alignment.CenterVertically) {
                Text("Equalizador", color = Color.White, fontSize = 20.sp, fontWeight = FontWeight.Bold, modifier = Modifier.weight(1f))
                Switch(
                    checked = state.enabled,
                    onCheckedChange = onEnabled,
                    colors = SwitchDefaults.colors(checkedTrackColor = Accent, checkedThumbColor = Color.White),
                )
            }

            val names = EqSettings.presets.map { it.name } + if (state.preset == EqSettings.CUSTOM) listOf(EqSettings.CUSTOM) else emptyList()
            LazyRow(
                contentPadding = PaddingValues(horizontal = 16.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                modifier = Modifier.padding(vertical = 12.dp),
            ) {
                items(names) { name ->
                    FilterChip(
                        selected = state.preset == name,
                        onClick = { onPreset(name) },
                        label = { Text(name) },
                        colors = FilterChipDefaults.filterChipColors(
                            selectedContainerColor = Color.White,
                            selectedLabelColor = Color(0xFF121212),
                            labelColor = Color.White,
                        ),
                    )
                }
            }

            Row(
                Modifier.fillMaxWidth().padding(horizontal = 12.dp),
                horizontalArrangement = Arrangement.SpaceEvenly,
            ) {
                EqDsp.FREQUENCIES.forEachIndexed { band, freq ->
                    val gain = state.gains[band]
                    Column(horizontalAlignment = Alignment.CenterHorizontally) {
                        Text(
                            when {
                                gain == 0f -> "0"
                                gain > 0f -> "+" + formatDb(gain)
                                else -> formatDb(gain)
                            },
                            color = SecondaryText,
                            fontSize = 11.sp,
                        )
                        VerticalGainSlider(
                            value = gain,
                            active = state.enabled,
                            onChange = { onGain(band, it) },
                            modifier = Modifier.padding(vertical = 6.dp).width(30.dp).height(190.dp),
                        )
                        Text(if (freq >= 1000) "${(freq / 1000).toInt()}k" else "${freq.toInt()}", color = Color.White, fontSize = 11.sp)
                    }
                }
            }

            Spacer(Modifier.height(12.dp))
            Text(
                "Graves à esquerda, agudos à direita, de −12 a +12 dB. Toque duas vezes numa barra para zerar.",
                color = SecondaryText,
                fontSize = 12.sp,
                modifier = Modifier.padding(horizontal = 20.dp),
            )
            Row(
                Modifier.fillMaxWidth().padding(start = 20.dp, end = 20.dp, top = 12.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Column(Modifier.weight(1f)) {
                    Text("Modo preciso", color = Color.White, fontSize = 15.sp, fontWeight = FontWeight.SemiBold)
                    Text(
                        if (state.precise) "Filtro do app, igual ao do PC. Gasta mais bateria."
                        else if (!EqSettings.chipEqAvailable) "Este celular não tem equalizador no chip de som: o app usa o próprio filtro."
                        else "Desligado: usa o equalizador do chip de som" +
                            (if (EqSettings.chipBands > 0) " (${EqSettings.chipBands} pontos)" else "") +
                            ", que quase não gasta bateria. O som fica bem parecido com o do PC.",
                        color = SecondaryText,
                        fontSize = 12.sp,
                    )
                }
                Switch(
                    checked = state.precise,
                    onCheckedChange = onPrecise,
                    colors = SwitchDefaults.colors(checkedTrackColor = Accent, checkedThumbColor = Color.White),
                    modifier = Modifier.padding(start = 12.dp),
                )
            }
        }
    }
}

private fun formatDb(v: Float) = if (v % 1f == 0f) v.toInt().toString() else "%.1f".format(v)

/** Barra vertical de −12 a +12 dB: arrastar ou tocar escolhe o valor; dois toques volta para 0. */
@Composable
private fun VerticalGainSlider(value: Float, active: Boolean, onChange: (Float) -> Unit, modifier: Modifier) {
    val change by rememberUpdatedState(onChange)
    fun valueAt(y: Float, height: Int) =
        EqDsp.MAX_DB - (y / height).coerceIn(0f, 1f) * (EqDsp.MAX_DB - EqDsp.MIN_DB)

    Canvas(
        modifier
            .pointerInput(Unit) {
                detectTapGestures(
                    onDoubleTap = { change(0f) },
                    onTap = { change(valueAt(it.y, size.height)) },
                )
            }
            .pointerInput(Unit) {
                detectVerticalDragGestures { c, _ ->
                    c.consume()
                    change(valueAt(c.position.y, size.height))
                }
            },
    ) {
        val x = size.width / 2
        val thumbR = 8.dp.toPx()
        val top = thumbR
        val bottom = size.height - thumbR
        fun yOf(db: Float) = top + (EqDsp.MAX_DB - db) / (EqDsp.MAX_DB - EqDsp.MIN_DB) * (bottom - top)
        val zero = yOf(0f)
        val y = yOf(value)
        val color = if (active) Color.White else Color(0x80FFFFFF)

        drawLine(Color(0x33FFFFFF), Offset(x, top), Offset(x, bottom), strokeWidth = 4.dp.toPx(), cap = StrokeCap.Round)
        drawLine(Color(0x55FFFFFF), Offset(x - 7.dp.toPx(), zero), Offset(x + 7.dp.toPx(), zero), strokeWidth = 1.dp.toPx())
        drawLine(color, Offset(x, zero), Offset(x, y), strokeWidth = 4.dp.toPx(), cap = StrokeCap.Round)
        drawCircle(color, radius = thumbR, center = Offset(x, y))
    }
}
