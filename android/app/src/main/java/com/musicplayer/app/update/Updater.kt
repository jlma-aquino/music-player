package com.musicplayer.app.update

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.core.content.FileProvider
import com.musicplayer.app.BuildConfig
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.File
import java.net.HttpURLConnection
import java.net.URL

/** Uma versão publicada no GitHub Releases. */
data class Release(val version: String, val notes: String, val apkUrl: String, val apkSize: Long)

sealed interface UpdateState {
    data object Idle : UpdateState
    data object Checking : UpdateState
    data class Available(val release: Release) : UpdateState
    data class Downloading(val release: Release, val progress: Float) : UpdateState
    data class Ready(val release: Release) : UpdateState
    data class Failed(val message: String) : UpdateState
}

/**
 * Atualização do próprio app pelo GitHub Releases (repositório em BuildConfig.UPDATE_REPO).
 *
 * Procura no máximo a cada 12 h (uma consulta pequena, só com o app aberto: nada roda em segundo plano),
 * baixa o APK para o cache e abre o instalador do Android, onde a pessoa confirma.
 * O Android só aceita se o APK novo tiver a mesma assinatura do instalado.
 */
object Updater {
    private const val PREFS = "updater"
    private const val CHECK_EVERY_MS = 12 * 60 * 60 * 1000L

    private val _state = MutableStateFlow<UpdateState>(UpdateState.Idle)
    val state: StateFlow<UpdateState> = _state.asStateFlow()

    val currentVersion: String get() = BuildConfig.VERSION_NAME

    /** Versão que a pessoa mandou "ignorar" no aviso (o aviso some até sair outra mais nova). */
    fun isDismissed(context: Context, version: String) =
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getString("dismissed", null) == version

    fun dismiss(context: Context, version: String) {
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit().putString("dismissed", version).apply()
    }

    /** Procura versão nova. [manual] ignora o intervalo e mostra "já está atualizado". Retorna uma mensagem para a tela (ou null). */
    suspend fun check(context: Context, manual: Boolean): String? {
        val s = _state.value
        if (s is UpdateState.Checking || s is UpdateState.Downloading) return null
        val prefs = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        val now = System.currentTimeMillis()
        if (!manual && now - prefs.getLong("lastCheck", 0) < CHECK_EVERY_MS) return null

        _state.value = UpdateState.Checking
        val result = runCatching { withContext(Dispatchers.IO) { fetchLatest() } }
        prefs.edit().putLong("lastCheck", now).apply()
        val release = result.getOrElse {
            _state.value = UpdateState.Idle
            return if (manual) "Não deu para procurar atualização: ${it.message ?: "sem internet?"}" else null
        }
        return if (release != null && isNewer(release.version, currentVersion)) {
            _state.value = UpdateState.Available(release)
            null
        } else {
            _state.value = UpdateState.Idle
            if (manual) "O app já está na versão mais nova ($currentVersion)" else null
        }
    }

    private fun fetchLatest(): Release? {
        val conn = URL("https://api.github.com/repos/${BuildConfig.UPDATE_REPO}/releases/latest").openConnection() as HttpURLConnection
        conn.connectTimeout = 15_000
        conn.readTimeout = 15_000
        conn.setRequestProperty("Accept", "application/vnd.github+json")
        conn.setRequestProperty("User-Agent", "MusicPlayer-Android")
        try {
            if (conn.responseCode == 404) return null // ainda não há nenhuma versão publicada
            if (conn.responseCode != 200) error("GitHub respondeu ${conn.responseCode}")
            val json = JSONObject(conn.inputStream.bufferedReader().use { it.readText() })
            val assets = json.getJSONArray("assets")
            for (i in 0 until assets.length()) {
                val a = assets.getJSONObject(i)
                if (a.getString("name").endsWith(".apk", ignoreCase = true)) {
                    return Release(
                        version = json.getString("tag_name").removePrefix("v"),
                        notes = json.optString("body").trim(),
                        apkUrl = a.getString("browser_download_url"),
                        apkSize = a.getLong("size"),
                    )
                }
            }
            return null
        } finally {
            conn.disconnect()
        }
    }

    /** "0.10.0" > "0.9.3": compara número por número. */
    fun isNewer(candidate: String, current: String): Boolean {
        fun parts(v: String) = v.split('.', '-').map { p -> p.takeWhile(Char::isDigit).toIntOrNull() ?: 0 }
        val a = parts(candidate)
        val b = parts(current)
        for (i in 0 until maxOf(a.size, b.size)) {
            val x = a.getOrElse(i) { 0 }
            val y = b.getOrElse(i) { 0 }
            if (x != y) return x > y
        }
        return false
    }

    private fun apkFile(context: Context) = File(context.cacheDir, "updates/update.apk")

    /** Baixa o APK da versão nova (com progresso) e, se der certo, já abre o instalador. */
    suspend fun download(context: Context, release: Release) {
        if (_state.value is UpdateState.Downloading) return
        _state.value = UpdateState.Downloading(release, 0f)
        val file = apkFile(context)
        val ok = runCatching {
            withContext(Dispatchers.IO) {
                file.parentFile?.mkdirs()
                val part = File(file.parentFile, "update.apk.part")
                val conn = URL(release.apkUrl).openConnection() as HttpURLConnection // segue o redirecionamento do GitHub
                conn.connectTimeout = 15_000
                conn.readTimeout = 30_000
                conn.setRequestProperty("User-Agent", "MusicPlayer-Android")
                try {
                    if (conn.responseCode != 200) error("download respondeu ${conn.responseCode}")
                    val total = conn.contentLengthLong.takeIf { it > 0 } ?: release.apkSize
                    var done = 0L
                    var lastShown = 0f
                    conn.inputStream.use { input ->
                        part.outputStream().use { out ->
                            val buf = ByteArray(64 * 1024)
                            while (true) {
                                val n = input.read(buf)
                                if (n < 0) break
                                out.write(buf, 0, n)
                                done += n
                                val p = if (total > 0) done.toFloat() / total else 0f
                                if (p - lastShown >= 0.01f) {
                                    lastShown = p
                                    _state.value = UpdateState.Downloading(release, p)
                                }
                            }
                        }
                    }
                    if (release.apkSize > 0 && done != release.apkSize) error("arquivo incompleto")
                } finally {
                    conn.disconnect()
                }
                if (!part.renameTo(file)) {
                    file.delete()
                    if (!part.renameTo(file)) error("não deu para salvar")
                }
            }
        }
        ok.onSuccess {
            _state.value = UpdateState.Ready(release)
            install(context)
        }.onFailure {
            _state.value = UpdateState.Failed("Não deu para baixar a atualização: ${it.message}")
        }
    }

    /**
     * Abre o instalador do Android com o APK baixado.
     * Na primeira vez o Android pede para permitir que o Music Player instale apps: abre essa tela.
     * Retorna false se precisou pedir a permissão (a pessoa volta e toca em "Instalar" de novo).
     */
    fun install(context: Context): Boolean {
        val file = apkFile(context)
        if (!file.exists()) {
            _state.value = UpdateState.Idle
            return false
        }
        if (Build.VERSION.SDK_INT >= 26 && !context.packageManager.canRequestPackageInstalls()) {
            val settings = Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:${context.packageName}"))
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            context.startActivity(settings)
            return false
        }
        val uri = FileProvider.getUriForFile(context, "${context.packageName}.updates", file)
        val intent = Intent(Intent.ACTION_VIEW)
            .setDataAndType(uri, "application/vnd.android.package-archive")
            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)
        context.startActivity(intent)
        return true
    }

    /** Ao abrir o app numa versão já atualizada: apaga o APK que sobrou no cache. */
    fun cleanup(context: Context) {
        val s = _state.value
        if (s is UpdateState.Ready && !isNewer(s.release.version, currentVersion)) _state.value = UpdateState.Idle
        if (_state.value !is UpdateState.Ready && _state.value !is UpdateState.Downloading) {
            File(context.cacheDir, "updates").deleteRecursively()
        }
    }

    fun clearFailure() {
        if (_state.value is UpdateState.Failed) _state.value = UpdateState.Idle
    }
}
