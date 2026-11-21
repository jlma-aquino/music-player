package com.musicplayer.app.ui

import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.musicplayer.app.update.UpdateState

/** Aviso de versão nova do app: novidades, baixar (com progresso) e instalar. */
@Composable
fun UpdateDialog(state: UpdateState, currentVersion: String, onUpdate: () -> Unit, onLater: () -> Unit) {
    val release = when (state) {
        is UpdateState.Available -> state.release
        is UpdateState.Downloading -> state.release
        is UpdateState.Ready -> state.release
        else -> null
    }
    val downloading = state is UpdateState.Downloading
    AlertDialog(
        onDismissRequest = { if (!downloading) onLater() },
        containerColor = SurfaceColor,
        title = {
            Text(if (state is UpdateState.Failed) "Atualização" else "Versão nova: ${release?.version}", color = Color.White)
        },
        text = {
            Column {
                when (state) {
                    is UpdateState.Failed -> Text(state.message, color = SecondaryText)
                    else -> {
                        Text("Você está na $currentVersion.", color = SecondaryText, fontSize = 13.sp)
                        val notes = release?.notes.orEmpty()
                        if (notes.isNotEmpty()) {
                            Text(
                                notes,
                                color = Color.White, fontSize = 14.sp,
                                modifier = Modifier.padding(top = 8.dp).heightIn(max = 260.dp).verticalScroll(rememberScrollState()),
                            )
                        }
                        if (state is UpdateState.Downloading) {
                            Text("Baixando… ${(state.progress * 100).toInt()}%", color = SecondaryText, fontSize = 13.sp, modifier = Modifier.padding(top = 12.dp))
                            LinearProgressIndicator(
                                progress = { state.progress },
                                modifier = Modifier.fillMaxWidth().padding(top = 4.dp),
                                color = Color.White, trackColor = Color(0x33FFFFFF),
                            )
                        }
                        if (state is UpdateState.Ready) {
                            Text(
                                "Baixada. Confirme em \"Instalar\" na tela do Android; músicas, playlists e ajustes continuam.",
                                color = SecondaryText, fontSize = 13.sp, modifier = Modifier.padding(top = 12.dp),
                            )
                        }
                    }
                }
            }
        },
        confirmButton = {
            when (state) {
                is UpdateState.Available -> TextButton(onClick = onUpdate) { Text("Atualizar", color = Accent) }
                is UpdateState.Ready -> TextButton(onClick = onUpdate) { Text("Instalar", color = Accent) }
                is UpdateState.Failed -> TextButton(onClick = onLater) { Text("OK") }
                else -> {}
            }
        },
        dismissButton = {
            if (!downloading && state !is UpdateState.Failed) TextButton(onClick = onLater) { Text("Depois") }
        },
    )
}
