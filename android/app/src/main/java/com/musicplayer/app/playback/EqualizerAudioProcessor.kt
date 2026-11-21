package com.musicplayer.app.playback

import androidx.media3.common.C
import androidx.media3.common.audio.AudioProcessor.AudioFormat
import androidx.media3.common.audio.AudioProcessor.UnhandledAudioFormatException
import androidx.media3.common.audio.BaseAudioProcessor
import androidx.media3.common.util.UnstableApi
import java.nio.ByteBuffer
import java.nio.ByteOrder
import kotlin.math.roundToInt

/**
 * Aplica o equalizador no som que o ExoPlayer decodificou (PCM 16 bits), antes de ir para o alto-falante.
 * Com o equalizador desligado, copia direto (e o serviço usa o modo econômico do chip, que nem passa por aqui).
 */
@UnstableApi
class EqualizerAudioProcessor : BaseAudioProcessor() {

    private var dsp: EqDsp? = null
    private var appliedVersion = -1

    override fun onConfigure(inputAudioFormat: AudioFormat): AudioFormat {
        if (inputAudioFormat.encoding != C.ENCODING_PCM_16BIT) throw UnhandledAudioFormatException(inputAudioFormat)
        dsp = EqDsp(inputAudioFormat.channelCount, inputAudioFormat.sampleRate)
        appliedVersion = -1
        return inputAudioFormat // sempre ativo: ligar/desligar o EQ funciona na hora, sem reconfigurar
    }

    override fun queueInput(inputBuffer: ByteBuffer) {
        val size = inputBuffer.remaining()
        if (size == 0) return
        val out = replaceOutputBuffer(size)
        val eq = dsp
        if (eq == null) {
            out.put(inputBuffer).flip()
            return
        }
        val version = EqSettings.version
        if (version != appliedVersion) {
            appliedVersion = version
            val s = EqSettings.state.value
            // Só no modo preciso; no econômico quem equaliza é o chip de som (o som nem passa por aqui).
            eq.update(s.gains, EqSettings.useAppFilter(s))
        }
        if (!eq.active) {
            out.put(inputBuffer).flip()
            return
        }
        inputBuffer.order(ByteOrder.nativeOrder())
        val channels = inputAudioFormat.channelCount
        var ch = 0
        while (inputBuffer.remaining() >= 2) {
            val x = inputBuffer.short / 32768f
            val y = eq.process(x, ch)
            out.putShort((y * 32767f).roundToInt().coerceIn(-32768, 32767).toShort())
            ch = if (ch + 1 == channels) 0 else ch + 1
        }
        out.flip()
    }

    override fun onFlush() {
        dsp?.reset()
    }

    override fun onReset() {
        dsp = null
        appliedVersion = -1
    }
}
