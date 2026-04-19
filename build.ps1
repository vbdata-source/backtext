# Build-Skript für Backtext.
# Erzeugt eine Single-File-EXE unter .\publish\Backtext.exe

param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

Write-Host "Backtext - Build gestartet (Configuration: $Configuration)" -ForegroundColor Cyan

$project = Join-Path $PSScriptRoot "Backtext\Backtext.csproj"
$publishDir = Join-Path $PSScriptRoot "publish"

if (Test-Path $publishDir) {
    Remove-Item $publishDir -Recurse -Force
}

dotnet publish $project `
    -c $Configuration `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -o $publishDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish ist mit Exit-Code $LASTEXITCODE fehlgeschlagen."
}

Write-Host ""
Write-Host "Fertig! $publishDir\Backtext.exe" -ForegroundColor Green
Write-Host "    Tipp: in den Autostart-Ordner kopieren (Win+R -> shell:startup)"
