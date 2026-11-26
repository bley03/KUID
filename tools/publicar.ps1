<#
.SYNOPSIS
  Prepara una versión nueva de KUID para las actualizaciones automáticas.

.DESCRIPTION
  1) Pone la versión en KUID.csproj   2) dotnet publish (autocontenido, win-x64)
  3) Compila el instalador con Inno Setup   4) Calcula el SHA-256
  5) Escribe dist\update.json (el manifiesto que lee la app)

  Al terminar, sube a tu hosting los DOS archivos de la carpeta dist\:
  el instalador (KUID_Setup_X.Y.Z.exe) y update.json.

.EXAMPLE
  # GitHub Releases (crea el release con la etiqueta vX.Y.Z y adjunta los dos archivos)
  powershell -ExecutionPolicy Bypass -File tools\publicar.ps1 -Version 1.1.0 -Repo usuario/repositorio -Notas "Arreglos de la Papelera."

.EXAMPLE
  # Hosting propio: carpeta pública donde subirás el instalador
  powershell -ExecutionPolicy Bypass -File tools\publicar.ps1 -Version 1.1.0 -BaseUrl https://midominio.com/kuid
#>
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Notas = "",
    [string]$Repo = "",
    [string]$BaseUrl = "",
    [switch]$Obligatoria
)

$ErrorActionPreference = "Stop"

if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "La versión debe tener el formato X.Y.Z (por ejemplo 1.1.0)." }
if (-not $Repo -and -not $BaseUrl) { throw "Indica -Repo usuario/repositorio (GitHub Releases) o -BaseUrl https://... (hosting propio)." }

$raiz     = Split-Path -Parent $PSScriptRoot
$csproj   = Join-Path $raiz "KUID.csproj"
$publish  = Join-Path $raiz "publish"
$dist     = Join-Path $raiz "dist"
$iss      = Join-Path $raiz "installer\KUID.iss"
$instalador = "KUID_Setup_$Version.exe"

# --- Inno Setup ---
$candidatos = @(
    (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"),
    (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe"),
    (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
)
$iscc = $candidatos | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) { throw "No encuentro Inno Setup 6 (ISCC.exe). Instálalo gratis desde https://jrsoftware.org/isdl.php y vuelve a ejecutar." }

# --- 1) Versión en el csproj ---
Write-Host "1/5 Versión $Version en KUID.csproj"
$texto = [System.IO.File]::ReadAllText($csproj)
$nuevo = [regex]::Replace($texto, '(?<=<Version>)[^<]+(?=</Version>)', $Version)
if ($nuevo -eq $texto -and $texto -notmatch "<Version>$([regex]::Escape($Version))</Version>") { throw "No encontré <Version> en KUID.csproj." }
[System.IO.File]::WriteAllText($csproj, $nuevo, (New-Object System.Text.UTF8Encoding($true)))

# --- 2) Publicar ---
Write-Host "2/5 dotnet publish (puede tardar)"
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish $csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 -o $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish falló." }

# --- 3) Instalador ---
Write-Host "3/5 Instalador con Inno Setup"
New-Item -ItemType Directory -Force -Path $dist | Out-Null
& $iscc "/DAppVersion=$Version" $iss
if ($LASTEXITCODE -ne 0) { throw "ISCC (Inno Setup) falló." }
$rutaInstalador = Join-Path $dist $instalador
if (-not (Test-Path $rutaInstalador)) { throw "No se generó $rutaInstalador." }

# --- 4) SHA-256 ---
Write-Host "4/5 SHA-256"
$sha = (Get-FileHash -Algorithm SHA256 -Path $rutaInstalador).Hash

# --- 5) Manifiesto ---
Write-Host "5/5 update.json"
if ($Repo) { $urlDescarga = "https://github.com/$Repo/releases/download/v$Version/$instalador" }
else       { $urlDescarga = ($BaseUrl.TrimEnd('/')) + "/$instalador" }

$manifiesto = [ordered]@{
    version     = $Version
    notes       = $Notas
    downloadUrl = $urlDescarga
    sha256      = $sha
    mandatory   = [bool]$Obligatoria
}
$json = $manifiesto | ConvertTo-Json
[System.IO.File]::WriteAllText((Join-Path $dist "update.json"), $json, (New-Object System.Text.UTF8Encoding($false)))

Write-Host ""
Write-Host "Listo. Archivos en: $dist" -ForegroundColor Green
Write-Host "  - $instalador"
Write-Host "  - update.json"
Write-Host "SHA-256: $sha"
if ($Repo) {
    Write-Host ""
    Write-Host "Siguiente paso: en https://github.com/$Repo/releases/new crea el release con la etiqueta v$Version y adjunta esos DOS archivos."
} else {
    Write-Host ""
    Write-Host "Siguiente paso: sube esos DOS archivos a $BaseUrl (update.json en la URL que pusiste en UpdateService.ManifestUrl)."
}
