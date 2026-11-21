package com.musicplayer.app.data

import android.content.Context
import androidx.core.content.edit
import androidx.media3.common.Player

/** Lembra a fila, a música, a posição, o aleatório e o repetir entre uma vez e outra. */
object PlaybackStateStore {

    data class Saved(
        val ids: List<Long>,
        val currentId: Long,
        val positionMs: Long,
        val shuffle: Boolean,
        val repeatMode: Int,
    )

    private const val PREFS = "playback"

    fun save(context: Context, player: Player) {
        if (player.mediaItemCount == 0) return
        val ids = (0 until player.mediaItemCount).joinToString(",") { player.getMediaItemAt(it).mediaId }
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit {
            putString("ids", ids)
            putLong("current", player.currentMediaItem?.mediaId?.toLongOrNull() ?: -1)
            putLong("position", player.currentPosition.coerceAtLeast(0))
            putBoolean("shuffle", player.shuffleModeEnabled)
            putInt("repeat", player.repeatMode)
        }
    }

    fun load(context: Context): Saved? {
        val prefs = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        val ids = prefs.getString("ids", null)?.split(',')?.mapNotNull { it.toLongOrNull() }.orEmpty()
        if (ids.isEmpty()) return null
        return Saved(
            ids = ids,
            currentId = prefs.getLong("current", ids.first()),
            positionMs = prefs.getLong("position", 0),
            shuffle = prefs.getBoolean("shuffle", false),
            repeatMode = prefs.getInt("repeat", Player.REPEAT_MODE_OFF),
        )
    }
}
