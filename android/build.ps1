# Compila o app Android e (opcionalmente) instala no celular conectado.
#   .\build.ps1            -> gera o APK de teste (app\build\outputs\apk\debug\app-debug.apk)
#   .\build.ps1 -Install   -> gera e instala no celular (precisa estar conectado: adb devices)
#   .\build.ps1 -Release   -> gera o APK otimizado (menor e mais rápido)
param([switch]$Install, [switch]$Release)

# Não usar 'Stop': o Gradle escreve progresso na saída de erro e o PowerShell 5 pararia o script.
# Os erros de verdade são conferidos pelo código de saída ($LASTEXITCODE).
$ErrorActionPreference = 'Continue'
# Tudo fica em E:\Android (o C: tem pouco espaço, e assim funciona fora do app do Claude também).
$env:JAVA_HOME = 'E:\Android\jdk'
$env:ANDROID_HOME = 'E:\Android\sdk'
$env:ANDROID_USER_HOME = 'E:\Android\user-home'
$env:GRADLE_USER_HOME = 'E:\Android\gradle-home'
$env:PATH = "E:\Android\jdk\bin;E:\Android\sdk\platform-tools;$env:PATH"

Push-Location $PSScriptRoot
try {
    $task = if ($Release) { 'assembleRelease' } else { 'assembleDebug' }
    & .\gradlew.bat $task --console=plain
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    if ($Install) {
        $apk = if ($Release) { 'app\build\outputs\apk\release\app-release.apk' } else { 'app\build\outputs\apk\debug\app-debug.apk' }
        adb install -r $apk
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        adb shell am start -n com.musicplayer.app/.MainActivity
    }
}
finally {
    Pop-Location
}
