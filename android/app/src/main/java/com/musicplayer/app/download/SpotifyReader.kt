package com.musicplayer.app.download

import org.json.JSONObject
import java.net.HttpURLConnection
import java.net.URL

data class SpotifyTrack(val title: String, val artist: String, val durationSeconds: Int)
data class SpotifyCollection(val name: String, val kind: String, val tracks: List<SpotifyTrack>)

/**
 * Lê os nomes das músicas de um link do Spotify (playlist, álbum ou música) pela página pública
 * de "embed" — sem login nem chave. O mesmo método do player do PC.
 * O áudio do Spotify tem proteção (DRM); cada música é procurada no YouTube Music.
 */
object SpotifyReader {

    private val link = Regex("""(?:open\.spotify\.com/(?:intl-[a-z-]+/)?|spotify:)(playlist|album|track)[/:]([A-Za-z0-9]{10,})""", RegexOption.IGNORE_CASE)
    private val nextData = Regex("""<script id="__NEXT_DATA__" type="application/json">(.+?)</script>""", RegexOption.DOT_MATCHES_ALL)

    fun isSpotifyLink(text: String) = link.containsMatchIn(text.trim())

    /** Faz acesso à internet: chamar fora da thread da tela. */
    fun read(url: String): SpotifyCollection {
        val m = link.find(url.trim()) ?: throw IllegalArgumentException("isso não parece um link do Spotify")
        val kind = m.groupValues[1].lowercase()
        val id = m.groupValues[2]

        val conn = (URL("https://open.spotify.com/embed/$kind/$id").openConnection() as HttpURLConnection).apply {
            connectTimeout = 15_000
            readTimeout = 20_000
            setRequestProperty("User-Agent", "Mozilla/5.0 (Linux; Android 16) MusicPlayer/0.4")
        }
        val html = try {
            conn.inputStream.bufferedReader().use { it.readText() }
        } finally {
            conn.disconnect()
        }
        val json = nextData.find(html)?.groupValues?.get(1)
            ?: throw IllegalStateException("o Spotify não devolveu a lista (o link é público?)")

        val entity = JSONObject(json).getJSONObject("props").getJSONObject("pageProps")
            .getJSONObject("state").getJSONObject("data").getJSONObject("entity")
        val name = entity.optString("name").ifBlank { entity.optString("title", "Spotify") }

        val tracks = ArrayList<SpotifyTrack>()
        val list = entity.optJSONArray("trackList")
        if (list != null) {
            for (i in 0 until list.length()) {
                val t = list.getJSONObject(i)
                val title = t.optString("title").trim()
                if (title.isEmpty()) continue
                tracks += SpotifyTrack(title, t.optString("subtitle").replace(' ', ' ').trim(), (t.optLong("duration") / 1000).toInt())
            }
        } else if (kind == "track") {
            val artists = entity.optJSONArray("artists")
            val artist = if (artists == null) "" else (0 until artists.length()).joinToString(", ") { artists.getJSONObject(it).optString("name") }
            tracks += SpotifyTrack(name, artist, (entity.optLong("duration") / 1000).toInt())
        }
        if (tracks.isEmpty()) throw IllegalStateException("não encontrei músicas nesse link")
        return SpotifyCollection(name, kind, tracks)
    }
}
