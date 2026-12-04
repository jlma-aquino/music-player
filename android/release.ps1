# Publica uma versão nova do app Android no GitHub Releases.
# Os celulares com o app instalado veem o aviso "Versão nova" na próxima vez que abrirem o app.
#
#   .\release.ps1 -Version 0.6.0 -Notes "- Novidade 1`n- Correção 2"
#
# Precisa de: android\signing (a chave das versões publicadas), GitHub CLI logado (E:\Android\gh),
# e tudo já commitado (o script só muda o número da versão).
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Notes
)
$ErrorActionPreference = 'Continue'
$env:GH_CONFIG_DIR = 'E:\Android\gh-config'
$gh = 'E:\Android\gh\bin\gh.exe'
$root = Split-Path $PSScriptRoot -Parent
$gradleFile = Join-Path $PSScriptRoot 'app\build.gradle.kts'

if ($Version -notmatch '^\d+\.\d+\.\d+$') { Write-Error 'Versão no formato 1.2.3'; exit 1 }
if (-not (Test-Path (Join-Path $PSScriptRoot 'signing\signing.properties'))) {
    Write-Error 'Falta android\signing: sem a chave certa os celulares recusam a atualização.'; exit 1
}
if (git -C $root status --porcelain) { Write-Error 'Há mudanças sem commit. Faça o commit antes.'; exit 1 }

# versionCode: 0.6.0 -> 60, 1.2.3 -> 10203 (sempre maior que o anterior).
$p = $Version.Split('.') | ForEach-Object { [int]$_ }
$code = if ($p[0] -eq 0) { $p[1] * 10 + $p[2] } else { $p[0] * 10000 + $p[1] * 100 + $p[2] }
# Lê e grava como UTF-8 (o Get-Content do PowerShell 5 lê como ANSI e estraga os acentos).
$text = [IO.File]::ReadAllText($gradleFile, [Text.Encoding]::UTF8)
$text = $text -replace 'versionCode = \d+', "versionCode = $code" -replace 'versionName = "[^"]+"', "versionName = `"$Version`""
[IO.File]::WriteAllText($gradleFile, $text, (New-Object Text.UTF8Encoding $false))

& (Join-Path $PSScriptRoot 'build.ps1') -Release
if ($LASTEXITCODE -ne 0) { Write-Error 'A compilação falhou.'; git -C $root checkout -- $gradleFile; exit 1 }

git -C $root commit -qam "Android $Version"
git -C $root push -q
$apk = Join-Path $env:TEMP "music-player-$Version.apk"
Copy-Item (Join-Path $PSScriptRoot 'app\build\outputs\apk\release\app-release.apk') $apk -Force
& $gh release create "v$Version" $apk --repo jlma-aquino/music-player --title "Android $Version" --notes $Notes
Remove-Item $apk
