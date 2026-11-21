package com.musicplayer.app.update

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class UpdaterTest {
    @Test
    fun comparaVersoesNumeroPorNumero() {
        assertTrue(Updater.isNewer("0.5.0", "0.4.0"))
        assertTrue(Updater.isNewer("0.10.0", "0.9.3"))
        assertTrue(Updater.isNewer("1.0", "0.99.99"))
        assertTrue(Updater.isNewer("0.5.1", "0.5"))
        assertFalse(Updater.isNewer("0.5.0", "0.5.0"))
        assertFalse(Updater.isNewer("0.5", "0.5.0"))
        assertFalse(Updater.isNewer("0.4.9", "0.5.0"))
    }
}
