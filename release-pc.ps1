# Publica uma versão nova do app de PC no GitHub Releases.
# Quem já usa o app no PC vê o aviso "Versão nova" na próxima vez que abrir.
#
#   .\release-pc.ps1 -Version 0.7.0 -Notes "- Novidade 1`n- Correção 2"
#   .\release-pc.ps1 -PackageOnly      # só gera dist\MusicPlayer-Windows.zip, sem publicar
#
# A tag é "pc-v0.7.0" e a versão NÃO é marcada como "latest": o app do celular procura as
# atualizações dele na versão "latest" (android\release.ps1), então uma versão só de PC não pode ocupar esse lugar.
param(
    [string]$Version,
    [string]$Notes,
    [switch]$PackageOnly
)
$ErrorActionPreference = 'Continue'
$env:GH_CONFIG_DIR = 'E:\Android\gh-config'
$gh = 'E:\Android\gh\bin\gh.exe'
$project = Join-Path $PSScriptRoot 'src\MusicPlayer\MusicPlayer.csproj'
$readme = Join-Path $PSScriptRoot 'README.md'
$dist = Join-Path $PSScriptRoot 'dist'
$folder = Join-Path $dist 'Music Player'
$zip = Join-Path $dist 'MusicPlayer-Windows.zip'
$utf8 = New-Object Text.UTF8Encoding $false

if (-not $PackageOnly) {
    if ($Version -notmatch '^\d+\.\d+\.\d+$') { Write-Error 'Versão no formato 1.2.3'; exit 1 }
    if (-not $Notes) { Write-Error 'Faltam as novidades (-Notes)'; exit 1 }
    if (git -C $PSScriptRoot status --porcelain) { Write-Error 'Há mudanças sem commit. Faça o commit antes.'; exit 1 }

    $text = [IO.File]::ReadAllText($project) -replace '<Version>[^<]+</Version>', "<Version>$Version</Version>"
    [IO.File]::WriteAllText($project, $text, $utf8)
    # Link direto do README para o .zip desta versão.
    $text = [IO.File]::ReadAllText($readme) -replace 'releases/download/pc-v[\d.]+/', "releases/download/pc-v$Version/"
    [IO.File]::WriteAllText($readme, $text, $utf8)
}

if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
& (Join-Path $PSScriptRoot 'build.ps1') -Release -Output $folder
if ($LASTEXITCODE -ne 0) {
    Write-Error 'A compilação falhou.'
    if (-not $PackageOnly) { git -C $PSScriptRoot checkout -- $project $readme }
    exit 1
}
Get-ChildItem $folder -Recurse -Filter *.pdb | Remove-Item
if (Test-Path $zip) { Remove-Item $zip }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($folder, $zip, 'Optimal', $true)
Write-Host ("Pacote: {0} ({1:N0} MB)" -f $zip, ((Get-Item $zip).Length / 1MB))
if ($PackageOnly) { exit 0 }

if (git -C $PSScriptRoot status --porcelain) { git -C $PSScriptRoot commit -qam "PC $Version" }
git -C $PSScriptRoot push -q
$notesFile = Join-Path $dist 'notes.md'
[IO.File]::WriteAllText($notesFile, $Notes, $utf8)
& $gh release create "pc-v$Version" $zip --repo jlma-aquino/music-player --title "Windows $Version" --notes-file $notesFile --latest=false
exit $LASTEXITCODE