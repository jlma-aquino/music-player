# Compila o Music Player e (opcionalmente) abre o app.
#   .\build.ps1           -> compila em Debug
#   .\build.ps1 -Run      -> compila e abre
#   .\build.ps1 -Release  -> gera a versão completa em .\app (roda sem .NET instalado)
# Para só USAR o player, não precisa compilar: abra .\app\MusicPlayer.exe
param([switch]$Run, [switch]$Release, [string]$Output)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'src\MusicPlayer\MusicPlayer.csproj'

# Procura um .NET 10 SDK: instalação normal (Arquivos de Programas), pasta do usuário, ou o que estiver no PATH.
function Find-DotnetWithSdk10 {
    $candidates = @(
        (Join-Path $env:ProgramFiles 'dotnet'),
        (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'),
        (Join-Path $env:USERPROFILE '.dotnet')
    )
    $onPath = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($onPath) { $candidates = @(Split-Path $onPath.Source) + $candidates }

    foreach ($dir in $candidates | Select-Object -Unique) {
        $exe = Join-Path $dir 'dotnet.exe'
        if (-not (Test-Path $exe)) { continue }
        $sdks = & $exe --list-sdks 2>$null
        if ($sdks -match '^10\.') { return $dir }
    }
    return $null
}

$dotnetDir = Find-DotnetWithSdk10
if (-not $dotnetDir) {
    Write-Host ""
    Write-Host "Nao encontrei o .NET 10 SDK, necessario para COMPILAR o player." -ForegroundColor Yellow
    Write-Host "Baixe o instalador 'SDK 10.0.x - Windows x64' em:"
    Write-Host "  https://dotnet.microsoft.com/download/dotnet/10.0"
    Write-Host ""
    Write-Host "Para so USAR o player nao precisa de nada: abra $PSScriptRoot\app\MusicPlayer.exe"
    exit 1
}
$env:DOTNET_ROOT = $dotnetDir
$env:PATH = "$dotnetDir;$env:PATH"
$dotnet = Join-Path $dotnetDir 'dotnet.exe'

if ($Release) {
    $out = if ($Output) { $Output } else { Join-Path $PSScriptRoot 'app' }
    & $dotnet publish $project -c Release -r win-x64 --self-contained true -o $out
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Host "Pronto: $out\MusicPlayer.exe"
    if ($Run) { Start-Process (Join-Path $out 'MusicPlayer.exe') }
    exit 0
}

& $dotnet build $project -c Debug
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if ($Run) {
    Start-Process (Join-Path $PSScriptRoot 'src\MusicPlayer\bin\Debug\net10.0-windows10.0.19041.0\MusicPlayer.exe')
}
