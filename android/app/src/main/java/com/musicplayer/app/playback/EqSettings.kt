package com.musicplayer.app.playback

import android.content.Context
import androidx.core.content.edit
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlin.math.abs
import kotlin.math.roundToInt

data class EqPreset(val name: String, val gains: FloatArray)

/**
 * O que a tela do equalizador mostra.
 * [precise] = filtro próprio do app, igual ao do PC (gasta ~15% de um núcleo);
 * falso = equalizador do chip de som, que mantém o modo econômico (~1%).
 */
data class EqState(val enabled: Boolean, val preset: String, val gains: FloatArray, val precise: Boolean = false) {
    val isActive get() = enabled && gains.any { abs(it) > 0.01f }
}

/**
 * Ajustes do equalizador (os mesmos do PC), guardados no celular.
 * A tela muda aqui; o processador de áudio lê daqui no próximo bloco de som; o serviço é avisado
 * para desligar/religar o modo econômico do chip de som (que não passa pelo equalizador).
 */
object EqSettings {

    const val CUSTOM = "Personalizado"

    //                                       31  62 125 250 500  1k  2k  4k  8k 16k
    val presets = listOf(
        EqPreset("Plano", floatArrayOf(0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f)),
        EqPreset("Grave+", floatArrayOf(6f, 5f, 4f, 2f, 0f, 0f, 0f, 0f, 0f, 0f)),
        EqPreset("Grave forte", floatArrayOf(9f, 8f, 6f, 3f, 0f, -1f, 0f, 0f, 0f, 0f)),
        EqPreset("Rock", floatArrayOf(5f, 4f, 3f, 1f, -1f, -1f, 1f, 3f, 4f, 5f)),
        EqPreset("Pop", floatArrayOf(-1f, 0f, 2f, 4f, 5f, 4f, 2f, 0f, -1f, -1f)),
        EqPreset("Eletrônica", floatArrayOf(5f, 4f, 1f, 0f, -2f, 2f, 1f, 1f, 4f, 5f)),
        EqPreset("Hip-hop / Funk", floatArrayOf(5f, 4f, 1f, 3f, -1f, -1f, 1f, -1f, 2f, 3f)),
        EqPreset("Vocal", floatArrayOf(-2f, -3f, -3f, 1f, 4f, 4f, 3f, 1f, 0f, -2f)),
        EqPreset("Acústico", floatArrayOf(4f, 4f, 3f, 1f, 2f, 2f, 3f, 3f, 3f, 2f)),
        EqPreset("Clássica", floatArrayOf(4f, 3f, 3f, 2f, -1f, -1f, 0f, 2f, 3f, 4f)),
        EqPreset("Agudos+", floatArrayOf(0f, 0f, 0f, 0f, 0f, 1f, 3f, 5f, 6f, 7f)),
        EqPreset("Menos grave", floatArrayOf(-6f, -5f, -4f, -2f, 0f, 0f, 0f, 0f, 0f, 0f)),
    )

    private const val PREFS = "equalizer"
    private var prefs: android.content.SharedPreferences? = null
    private var custom = FloatArray(10)

    private val _state = MutableStateFlow(EqState(false, "Plano", FloatArray(10)))
    val state: StateFlow<EqState> = _state.asStateFlow()

    /**
     * Equalizador do chip de som disponível? Se o celular não tiver (ou falhar ao criar),
     * o app usa o próprio filtro mesmo no modo econômico.
     */
    @Volatile var chipEqAvailable = true
    /** Quantos pontos o equalizador do chip tem (para a tela explicar). 0 = desconhecido. */
    @Volatile var chipBands = 0

    /** O filtro do próprio app deve atuar? (modo preciso, ou celular sem equalizador no chip) */
    fun useAppFilter(s: EqState = _state.value) = s.isActive && (s.precise || !chipEqAvailable)

    /** Lido pelo processador de áudio (outra thread) para saber quando recalcular os filtros. */
    @Volatile var version = 0
        private set

    private val listeners = mutableListOf<(EqState) -> Unit>()

    fun init(context: Context) {
        if (prefs != null) return
        val p = context.applicationContext.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        prefs = p
        custom = p.getString("custom", null)?.split(',')?.mapNotNull { it.toFloatOrNull() }?.takeIf { it.size == 10 }?.toFloatArray()
            ?: FloatArray(10)
        val presetName = p.getString("preset", "Plano") ?: "Plano"
        val gains = if (presetName == CUSTOM) custom.copyOf() else presets.firstOrNull { it.name == presetName }?.gains?.copyOf() ?: FloatArray(10)
        set(EqState(p.getBoolean("enabled", false), presetName, gains, p.getBoolean("precise", false)), persist = false)
    }

    fun setPrecise(precise: Boolean) = set(_state.value.copy(precise = precise))

    fun addListener(listener: (EqState) -> Unit) { listeners += listener }
    fun removeListener(listener: (EqState) -> Unit) { listeners -= listener }

    fun setEnabled(enabled: Boolean) = set(_state.value.copy(enabled = enabled))

    /** Escolher um som (que não seja "Plano") já liga o equalizador. */
    fun applyPreset(name: String) {
        val gains = if (name == CUSTOM) custom.copyOf() else presets.firstOrNull { it.name == name }?.gains?.copyOf() ?: return
        set(_state.value.copy(enabled = _state.value.enabled || name != "Plano", preset = name, gains = gains))
    }

    /** Mexer numa barra vira "Personalizado" e liga o equalizador. Passos de 0,5 dB. */
    fun setGain(band: Int, db: Float) {
        val value = ((db.coerceIn(EqDsp.MIN_DB, EqDsp.MAX_DB)) * 2).roundToInt() / 2f
        val gains = _state.value.gains.copyOf().also { it[band] = value }
        custom = gains.copyOf()
        set(_state.value.copy(enabled = true, preset = CUSTOM, gains = gains))
    }

    fun currentGains(): FloatArray = _state.value.gains

    private fun set(newState: EqState, persist: Boolean = true) {
        _state.value = newState
        version++
        if (persist) prefs?.edit {
            putBoolean("enabled", newState.enabled)
            putBoolean("precise", newState.precise)
            putString("preset", newState.preset)
            putString("custom", custom.joinToString(","))
        }
        listeners.toList().forEach { it(newState) }
    }
}
