import java.util.Properties

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.plugin.compose")
}

// Chave que assina as versÃµes publicadas (android/signing, fora do Git).
// Todas as versÃµes precisam da MESMA chave, senÃ£o o Android recusa a atualizaÃ§Ã£o.
// Quem clonar o projeto sem essa pasta compila com a prÃ³pria chave de teste.
val signingProps = rootProject.file("signing/signing.properties").takeIf { it.exists() }?.let { f ->
    Properties().apply { f.inputStream().use(::load) }
}

android {
    namespace = "com.musicplayer.app"
    // As bibliotecas atuais (core-ktx 1.19, Compose 2026.09) exigem compilar contra o Android 17.2.
    // Isso nÃ£o muda em quais celulares o app roda (isso Ã© o minSdk).
    compileSdk {
        version = release(37) { minorApiLevel = 2 }
    }

    defaultConfig {
        applicationId = "com.musicplayer.app"
        minSdk = 26          // Android 8.0
        targetSdk = 36       // Android 16
        versionCode = 60
        versionName = "0.6.0"
        // SÃ³ 64 bits ARM (o Poco M7 e quase todo celular atual): o app fica bem menor.
        ndk { abiFilters += "arm64-v8a" }
        // Onde o app procura versÃµes novas (GitHub Releases).
        buildConfigField("String", "UPDATE_REPO", "\"jlma-aquino/music-player\"")
    }

    // O youtubedl-android executa Python, ffmpeg e QuickJS empacotados como bibliotecas nativas:
    // elas precisam ser extraÃ­das no celular para poderem rodar.
    packaging {
        jniLibs { useLegacyPackaging = true }
    }

    signingConfigs {
        if (signingProps != null) {
            create("publish") {
                storeFile = rootProject.file("signing/" + signingProps.getProperty("storeFile"))
                storePassword = signingProps.getProperty("storePassword")
                keyAlias = signingProps.getProperty("keyAlias")
                keyPassword = signingProps.getProperty("keyPassword")
            }
        }
    }

    buildTypes {
        val signing = signingConfigs.findByName("publish") ?: signingConfigs.getByName("debug")
        debug {
            signingConfig = signing
        }
        release {
            isMinifyEnabled = true      // app menor e mais rÃ¡pido
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
            // Fora da Play Store: assina com a chave do projeto (ou a de teste, para quem clonou).
            signingConfig = signing
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    buildFeatures {
        compose = true
        buildConfig = true
    }
}

dependencies {
    implementation(platform("androidx.compose:compose-bom:2026.09.00"))
    implementation("androidx.compose.material3:material3")
    implementation("androidx.activity:activity-compose:1.13.0")
    implementation("androidx.core:core-ktx:1.19.1")
    implementation("androidx.lifecycle:lifecycle-viewmodel-compose:2.11.1")
    implementation("androidx.lifecycle:lifecycle-runtime-compose:2.11.1")

    // Player: ExoPlayer + MediaSession (segundo plano, notificaÃ§Ã£o, tela de bloqueio, fone Bluetooth).
    implementation("androidx.media3:media3-exoplayer:1.11.1")
    implementation("androidx.media3:media3-session:1.11.1")

    // Cor da tela "Tocando agora" tirada da capa.
    implementation("androidx.palette:palette-ktx:1.1.0")

    // Segurar e arrastar para reordenar (fila e playlists).
    implementation("sh.calvin.reorderable:reorderable:3.1.0")

    // Testes no PC (mediÃ§Ã£o do equalizador com tons de teste).
    testImplementation("junit:junit:4.13.2")

    // Downloads: yt-dlp + Python + QuickJS (library) e ffmpeg (conversÃ£o para MP3, capa).
    implementation("io.github.junkfood02.youtubedl-android:library:0.18.1")
    implementation("io.github.junkfood02.youtubedl-android:ffmpeg:0.18.1")
}
