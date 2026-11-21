package com.musicplayer.app.playback

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.log10
import kotlin.math.max
import kotlin.math.sin

/**
 * Mede o equalizador com tons puros (como foi feito no PC) e grava a tabela em build/eq-medidas.txt.
 * Roda no PC: gradlew :app:testDebugUnitTest
 */
class EqDspTest {

    private val rate = 44100
    private val probe = EqDsp.FREQUENCIES
    private val report = StringBuilder()

    /** Ganho (dB) de um tom em [freq], ou o pico de saída se [peak]. */
    private fun measure(gains: FloatArray, enabled: Boolean, freq: Float, amp: Float = 0.1f, peak: Boolean = false): Double {
        val dsp = EqDsp(2, rate).apply { update(gains, enabled) }
        var inE = 0.0; var outE = 0.0; var maxOut = 0.0
        val total = rate * 3
        for (n in 0 until total) {
            val s = (amp * sin(2 * PI * freq * n / rate)).toFloat()
            for (ch in 0..1) {
                val y = dsp.process(s, ch)
                if (n > rate) { inE += s * s; outE += y * y; maxOut = max(maxOut, abs(y).toDouble()) }
            }
        }
        return if (peak) maxOut else 10 * log10(outE / inE)
    }

    private fun row(name: String, gains: FloatArray, enabled: Boolean = true): DoubleArray {
        val values = probe.map { measure(gains, enabled, it) }.toDoubleArray()
        report.append(name.padEnd(22)).append(values.joinToString("") { "%+7.1f".format(it) }).append('\n')
        return values
    }

    @Test
    fun medidas() {
        report.append("dB medidos (Hz)".padEnd(22)).append(probe.joinToString("") { (if (it >= 1000) "${(it / 1000).toInt()}k" else "${it.toInt()}").padStart(7) }).append('\n')

        val off = row("Desligado (Grave+)", floatArrayOf(6f, 5f, 4f, 2f, 0f, 0f, 0f, 0f, 0f, 0f), enabled = false)
        val flat = row("Plano", FloatArray(10))
        val bass = row("Grave+", floatArrayOf(6f, 5f, 4f, 2f, 0f, 0f, 0f, 0f, 0f, 0f))
        val treble = row("Agudos+", floatArrayOf(0f, 0f, 0f, 0f, 0f, 1f, 3f, 5f, 6f, 7f))
        val cut = row("Só 1k = -12", floatArrayOf(0f, 0f, 0f, 0f, 0f, -12f, 0f, 0f, 0f, 0f))

        val loudPeak = measure(floatArrayOf(9f, 8f, 6f, 3f, 0f, -1f, 0f, 0f, 0f, 0f), true, 62f, amp = 0.95f, peak = true)
        report.append("\nPico com sinal 0,95 em 62 Hz + Grave forte: %.3f (limite 1,000)\n".format(loudPeak))

        // Custo: 60 s de áudio estéreo com 10 bandas ativas.
        val dsp = EqDsp(2, rate).apply { update(floatArrayOf(5f, 4f, 3f, 1f, -1f, -1f, 1f, 3f, 4f, 5f), true) }
        val start = System.nanoTime()
        var sink = 0f
        for (n in 0 until rate * 60) for (ch in 0..1) sink += dsp.process(0.3f * sin(n * 0.0627f), ch)
        val ms = (System.nanoTime() - start) / 1_000_000
        report.append("Processar 60 s (10 bandas, estéreo) no PC: $ms ms ($sink)\n")

        File("build").mkdirs()
        File("build/eq-medidas.txt").writeText(report.toString())

        off.forEach { assertEquals(0.0, it, 0.01) }
        flat.forEach { assertEquals(0.0, it, 0.01) }
        assertEquals(6.0, bass[0] - bass[6], 1.5)       // graves ~6 dB acima dos médios
        assertEquals(7.0, treble[9] - treble[0], 1.5)   // agudos ~7 dB acima dos graves
        assertEquals(-12.0, cut[5], 0.5)                // corte exato em 1 kHz
        assertTrue("pico passou de 1,0", loudPeak <= 1.0)
    }
}
