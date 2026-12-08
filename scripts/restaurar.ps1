[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Archivo,
    [string]$Servicio = "ComedorApi",
    [string]$CarpetaDatos = "C:\ProgramData\Comedor",
    [int]$PuertoHttpLocal = 5080,
    [switch]$Force
)

$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

function Test-EsAdministrador {
    $identidad = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identidad)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-EsAdministrador)) {
    Write-Host "Este script necesita una consola de PowerShell ejecutada como administrador." -ForegroundColor Red
    exit 1
}

if (-not (Test-Path -LiteralPath $Archivo)) {
    Write-Host "No existe el archivo de respaldo '$Archivo'." -ForegroundColor Red
    exit 1
}

$bytes = [IO.File]::ReadAllBytes($Archivo)
if ($bytes.Length -lt 16 -or [Text.Encoding]::ASCII.GetString($bytes[0..15]) -ne "SQLite format 3`0") {
    Write-Host "El archivo no parece una base de datos SQLite válida." -ForegroundColor Red
    exit 1
}

$rutaBaseDatos = Join-Path $CarpetaDatos "comedor.db"
if (-not (Test-Path -LiteralPath $rutaBaseDatos)) {
    Write-Host "No existe la base de datos activa en '$rutaBaseDatos'." -ForegroundColor Red
    exit 1
}

if (-not $Force) {
    Write-Host "Se reemplazará la base de datos activa por '$Archivo'." -ForegroundColor Yellow
    $confirmacion = Read-Host "Escriba RESTAURAR para continuar"
    if ($confirmacion -ne "RESTAURAR") {
        Write-Host "Cancelado."
        exit 1
    }
}

$servicioExiste = $null -ne (Get-Service -Name $Servicio -ErrorAction SilentlyContinue)
if ($servicioExiste) {
    Write-Host "Deteniendo el servicio '$Servicio'..." -ForegroundColor Cyan
    Stop-Service -Name $Servicio -Force
    Start-Sleep -Seconds 2
}

$sello = Get-Date -Format "yyyyMMdd-HHmmss"
$carpetaSeguridad = Join-Path $CarpetaDatos "backups\antes-restaurar-$sello"
New-Item -ItemType Directory -Force -Path $carpetaSeguridad | Out-Null

foreach ($sufijo in @("", "-wal", "-shm")) {
    $origen = "$rutaBaseDatos$sufijo"
    if (Test-Path -LiteralPath $origen) {
        Copy-Item -LiteralPath $origen -Destination (Join-Path $carpetaSeguridad (Split-Path -Leaf $origen)) -Force
    }
}

Write-Host "Copia de seguridad de la base actual: $carpetaSeguridad" -ForegroundColor Green

Remove-Item -LiteralPath "$rutaBaseDatos-wal" -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath "$rutaBaseDatos-shm" -Force -ErrorAction SilentlyContinue

Copy-Item -LiteralPath $Archivo -Destination $rutaBaseDatos -Force

if ($servicioExiste) {
    Write-Host "Iniciando el servicio..." -ForegroundColor Cyan
    Start-Service -Name $Servicio

    $salud = $null
    for ($intento = 1; $intento -le 40; $intento++) {
        try {
            $salud = Invoke-RestMethod -Uri "http://127.0.0.1:$PuertoHttpLocal/api/salud" -TimeoutSec 2
            break
        }
        catch {
            Start-Sleep -Milliseconds 750
        }
    }

    if (-not $salud) {
        Write-Host "El servicio no respondió después de restaurar." -ForegroundColor Red
        Write-Host "Revise los logs en '$CarpetaDatos\logs' y el Visor de eventos."
        exit 1
    }

    Write-Host "Restauración completada; el servicio responde." -ForegroundColor Green
}
else {
    Write-Host "Restauración completada. El servicio '$Servicio' no está instalado; inicie la API manualmente." -ForegroundColor Green
}

Write-Host "Verifique las órdenes y los totales en la PWA antes de continuar operando."
