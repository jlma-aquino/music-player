package com.musicplayer.app.playback

import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.log10
import kotlin.math.max
import kotlin.math.pow
import kotlin.math.sign
import kotlin.math.sin
import kotlin.math.tanh

/**
 * Conta do equalizador de 10 bandas — a mesma do player do PC (filtros "peaking" biquad,
 * Q 1,41 = uma oitava, reserva de volume e limitador suave). Kotlin puro, sem Android:
 * é testada no PC com tons de teste (app/src/test).
 */
class EqDsp(private val channels: Int, private val sampleRate: Int) {

    companion object {
        val FREQUENCIES = floatArrayOf(31f, 62f, 125f, 250f, 500f, 1000f, 2000f, 4000f, 8000f, 16000f)
        const val MIN_DB = -12f
        const val MAX_DB = 12f
        private const val Q = 1.41f

        /**
         * Quanto a curva das 10 barras muda o volume numa frequência (dB), somando a resposta de cada
         * filtro. Usado para passar a curva para o equalizador do chip de som, que tem menos pontos.
         */
        fun responseDb(gainsDb: FloatArray, freq: Float, sampleRate: Float = 48000f): Float {
            var total = 0.0
            val w = 2 * PI * freq / sampleRate
            for (b in FREQUENCIES.indices) {
                if (abs(gainsDb[b]) < 0.01f || FREQUENCIES[b] >= sampleRate * 0.45f) continue
                val c = Biquad().apply { setPeaking(sampleRate, FREQUENCIES[b], Q, gainsDb[b]) }
                total += c.magnitudeDb(w)
            }
            return total.toFloat()
        }
    }

    private val filters = Array(channels) { arrayOfNulls<Biquad>(FREQUENCIES.size) }
    private var preamp = 1f

    /** Falso = desligado ou tudo em 0 dB: o áudio passa direto. */
    var active = false
        private set

    fun update(gainsDb: FloatArray, enabled: Boolean) {
        val wasActive = active
        active = enabled && gainsDb.any { abs(it) > 0.01f }
        if (!active) return
        if (!wasActive) for (ch in filters) ch.fill(null) // estado antigo dos filtros daria um estalo

        // Reserva de volume: abaixa o todo pela metade do maior reforço; o limitador cuida do resto.
        preamp = dbToLinear(-max(0f, gainsDb.max()) * 0.5f)

        for (b in FREQUENCIES.indices) {
            val f = FREQUENCIES[b]
            val usable = f < sampleRate * 0.45f && abs(gainsDb[b]) > 0.01f
            for (ch in 0 until channels) {
                filters[ch][b] = if (!usable) null
                else (filters[ch][b] ?: Biquad()).apply { setPeaking(sampleRate.toFloat(), f, Q, gainsDb[b]) }
            }
        }
    }

    /** Uma amostra (-1..1) de um canal. */
    fun process(sample: Float, channel: Int): Float {
        var y = sample * preamp
        for (f in filters[channel]) if (f != null) y = f.process(y)
        return softClip(y)
    }

    fun reset() {
        for (ch in filters) for (f in ch) f?.clearState()
    }

    private fun dbToLinear(db: Float) = 10f.pow(db / 20f)

    /** Limita picos acima de ±0,9 de forma suave (distorção bem menos audível que cortar seco). */
    private fun softClip(x: Float): Float {
        val knee = 0.9f
        val a = abs(x)
        if (a <= knee) return x
        return sign(x) * (knee + (1 - knee) * tanh((a - knee) / (1 - knee)))
    }

    /** Filtro biquad "peaking EQ" (fórmulas do Audio EQ Cookbook, as mesmas do NAudio no PC). */
    class Biquad {
        private var b0 = 1f; private var b1 = 0f; private var b2 = 0f; private var a1 = 0f; private var a2 = 0f
        private var x1 = 0f; private var x2 = 0f; private var y1 = 0f; private var y2 = 0f

        fun setPeaking(sampleRate: Float, freq: Float, q: Float, gainDb: Float) {
            val a = 10.0.pow(gainDb / 40.0)
            val w0 = 2 * PI * freq / sampleRate
            val alpha = sin(w0) / (2 * q)
            val cosW = cos(w0)
            val a0 = 1 + alpha / a
            b0 = ((1 + alpha * a) / a0).toFloat()
            b1 = (-2 * cosW / a0).toFloat()
            b2 = ((1 - alpha * a) / a0).toFloat()
            a1 = (-2 * cosW / a0).toFloat()
            a2 = ((1 - alpha / a) / a0).toFloat()
        }

        fun process(x: Float): Float {
            val y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
            x2 = x1; x1 = x
            y2 = y1; y1 = y
            return y
        }

        fun clearState() {
            x1 = 0f; x2 = 0f; y1 = 0f; y2 = 0f
        }

        /** Ganho do filtro (dB) na frequência angular [w] (radianos por amostra). */
        fun magnitudeDb(w: Double): Double {
            // |H(e^jw)|² = |b0 + b1·e^-jw + b2·e^-2jw|² / |1 + a1·e^-jw + a2·e^-2jw|²
            val c1 = cos(w); val s1 = sin(w); val c2 = cos(2 * w); val s2 = sin(2 * w)
            val nr = b0 + b1 * c1 + b2 * c2; val ni = -(b1 * s1 + b2 * s2)
            val dr = 1 + a1 * c1 + a2 * c2; val di = -(a1 * s1 + a2 * s2)
            return 10 * log10((nr * nr + ni * ni) / (dr * dr + di * di))
        }
    }
}
