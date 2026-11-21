package com.musicplayer.app.data

import android.content.Context
import android.net.Uri
import java.io.DataInputStream
import java.text.Normalizer

/**
 * Leitor mínimo de tags ID3v2 (título, artista, álbum) direto do arquivo MP3.
 *
 * Por quê: o leitor de músicas do HyperOS converte errado tags em UTF-16 e mostra
 * "Carn鞴oro" no lugar de "Carnívoro" (passa o texto por uma codificação chinesa).
 * Quando o nome vindo do sistema tem caracteres fora do lugar, o app relê do próprio arquivo.
 */
object Id3Reader {

    data class Tags(val title: String?, val artist: String?, val album: String?)

    private const val MAX_TAG_BYTES = 4 * 1024 * 1024

    fun read(context: Context, uri: Uri): Tags? = runCatching {
        context.contentResolver.openInputStream(uri)?.use { raw ->
            val input = DataInputStream(raw.buffered())
            val header = ByteArray(10)
            input.readFully(header)
            if (header[0] != 'I'.code.toByte() || header[1] != 'D'.code.toByte() || header[2] != '3'.code.toByte()) return null
            val major = header[3].toInt()
            if (major != 3 && major != 4) return null // ID3v2.2 usa outro formato; raro hoje
            val flags = header[5].toInt()
            val tagSize = syncsafe(header, 6)
            if (tagSize <= 0 || tagSize > MAX_TAG_BYTES) return null

            val tag = ByteArray(tagSize)
            input.readFully(tag)
            var pos = 0
            if (flags and 0x40 != 0) { // cabeçalho estendido
                val extSize = if (major == 4) syncsafe(tag, 0) else int32(tag, 0) + 4
                pos += extSize
            }

            var title: String? = null
            var artist: String? = null
            var album: String? = null
            while (pos + 10 <= tag.size) {
                val id = String(tag, pos, 4, Charsets.ISO_8859_1)
                if (id[0] == '\u0000') break // preenchimento: acabaram os frames
                val size = if (major == 4) syncsafe(tag, pos + 4) else int32(tag, pos + 4)
                val dataStart = pos + 10
                if (size <= 0 || dataStart + size > tag.size) break
                when (id) {
                    "TIT2" -> title = decodeText(tag, dataStart, size)
                    "TPE1" -> artist = decodeText(tag, dataStart, size)
                    "TALB" -> album = decodeText(tag, dataStart, size)
                }
                if (title != null && artist != null && album != null) break
                pos = dataStart + size
            }
            Tags(title, artist, album)
        }
    }.getOrNull()

    /** Frame de texto: 1º byte é a codificação (0 Latin-1, 1 UTF-16 com BOM, 2 UTF-16BE, 3 UTF-8). */
    private fun decodeText(buf: ByteArray, start: Int, size: Int): String? {
        if (size < 2) return null
        val charset = when (buf[start].toInt()) {
            0 -> Charsets.ISO_8859_1
            1 -> Charsets.UTF_16
            2 -> Charsets.UTF_16BE
            3 -> Charsets.UTF_8
            else -> return null
        }
        val text = String(buf, start + 1, size - 1, charset)
        // Vários valores (ID3v2.4) vêm separados por \u0000; BOMs repetidos também aparecem.
        val parts = text.split('\u0000').map { it.replace("﻿", "").trim() }.filter { it.isNotEmpty() }
        return parts.joinToString(", ").takeIf { it.isNotEmpty() }?.let(::normalize)
    }

    /** "Jacare" + acento solto (U+0301) vira "Jacaré": melhora a exibição e a pesquisa. */
    fun normalize(s: String): String = Normalizer.normalize(s, Normalizer.Form.NFC)

    /** Caracteres que não deveriam estar em nomes de músicas daqui (sinal da conversão errada). */
    fun looksGarbled(s: String): Boolean = s.any { c ->
        c.code in 0x2E80..0x9FFF || c.code in 0xF900..0xFAFF || c.code in 0xAC00..0xD7AF || c == '�'
    }

    private fun syncsafe(b: ByteArray, at: Int) =
        ((b[at].toInt() and 0x7F) shl 21) or ((b[at + 1].toInt() and 0x7F) shl 14) or
            ((b[at + 2].toInt() and 0x7F) shl 7) or (b[at + 3].toInt() and 0x7F)

    private fun int32(b: ByteArray, at: Int) =
        ((b[at].toInt() and 0xFF) shl 24) or ((b[at + 1].toInt() and 0xFF) shl 16) or
            ((b[at + 2].toInt() and 0xFF) shl 8) or (b[at + 3].toInt() and 0xFF)
}
