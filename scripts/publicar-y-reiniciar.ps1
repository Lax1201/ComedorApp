[CmdletBinding()]
param(
    [string]$Destino = "C:\Comedor\publicado",
    [string]$NombreServicio = "ComedorApi",
    [string]$Configuracion = "Release",
    [string]$CarpetaDatos = "C:\ProgramData\Comedor",
    [int]$PuertoHttpLocal = 5080,
    [switch]$OmitirRespaldo
)

$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

function Test-EsAdministrador {
    $identidad = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identidad)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-EsAdministrador)) {
    Write-Host "Este script necesita PowerShell ejecutado como administrador para detener e iniciar el servicio '$NombreServicio'." -ForegroundColor Red
    Write-Host "Abra PowerShell con 'Ejecutar como administrador' y ejecute de nuevo el script." -ForegroundColor Yellow
    exit 1
}

$servicio = Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue
if (-not $servicio) {
    Write-Host "No existe el servicio de Windows '$NombreServicio'." -ForegroundColor Red
    Write-Host "Este script actualiza una instalación existente. Para la instalación inicial use scripts\instalar-servicio.ps1." -ForegroundColor Yellow
    exit 1
}

$puertoHttps = 5081
$configHttps = Join-Path $CarpetaDatos "config\https.json"
if (Test-Path -LiteralPath $configHttps) {
    try {
        $jsonHttps = Get-Content -LiteralPath $configHttps -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($jsonHttps.Https.Port) { $puertoHttps = [int]$jsonHttps.Https.Port }
        if ($jsonHttps.Https.HttpLocalPort) { $PuertoHttpLocal = [int]$jsonHttps.Https.HttpLocalPort }
    }
    catch {
        Write-Host "Advertencia: no se pudo leer '$configHttps'; se usarán los puertos $PuertoHttpLocal/$puertoHttps." -ForegroundColor Yellow
    }
}

Write-Host "1/4 Deteniendo el servicio '$NombreServicio'..." -ForegroundColor Cyan
if ($servicio.Status -ne "Stopped") {
    Stop-Service -Name $NombreServicio -Force
    $servicio.WaitForStatus("Stopped", [TimeSpan]::FromSeconds(30))
}
Write-Host "Servicio detenido." -ForegroundColor Green

$ocupados = Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue |
    Where-Object { $_.LocalPort -in @($PuertoHttpLocal, $puertoHttps) }
if ($ocupados) {
    Write-Host "No se puede continuar: hay procesos usando los puertos $PuertoHttpLocal/$puertoHttps." -ForegroundColor Red
    foreach ($conexion in $ocupados) {
        $proceso = Get-Process -Id $conexion.OwningProcess -ErrorAction SilentlyContinue
        Write-Host "  Puerto $($conexion.LocalPort) -> PID $($conexion.OwningProcess) $($proceso.ProcessName) ($($proceso.Path))" -ForegroundColor Yellow
    }
    Write-Host "Si es la API de desarrollo, deténgala primero (por ejemplo: Stop-Process -Id <PID>) y vuelva a ejecutar este script." -ForegroundColor Yellow
    exit 1
}

if (-not $OmitirRespaldo) {
    $rutaDb = Join-Path $CarpetaDatos "comedor.db"
    if (Test-Path -LiteralPath $rutaDb) {
        $sello = Get-Date -Format "yyyyMMdd-HHmmss"
        $carpetaRespaldo = Join-Path $CarpetaDatos "backups\pre-actualizacion-$sello"
        New-Item -ItemType Directory -Force -Path $carpetaRespaldo | Out-Null
        foreach ($sufijo in @("", "-wal", "-shm")) {
            $archivo = "$rutaDb$sufijo"
            if (Test-Path -LiteralPath $archivo) {
                Copy-Item -LiteralPath $archivo -Destination (Join-Path $carpetaRespaldo (Split-Path -Leaf $archivo)) -Force
            }
        }
        Write-Host "Respaldo previo de la base: $carpetaRespaldo" -ForegroundColor Yellow
    }
}

Write-Host "2/4 Publicando la nueva versión en '$Destino'..." -ForegroundColor Cyan
$scriptPublicar = Join-Path $PSScriptRoot "publicar-produccion.ps1"
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $scriptPublicar -Destino $Destino -Configuracion $Configuracion
if ($LASTEXITCODE -ne 0) {
    Write-Host "Falló la publicación. El servicio '$NombreServicio' quedó detenido para evitar mezclar versiones." -ForegroundColor Red
    exit 1
}

$exe = Join-Path $Destino "api\Comedor.Api.exe"
$index = Join-Path $Destino "api\wwwroot\index.html"
if (-not (Test-Path -LiteralPath $exe) -or -not (Test-Path -LiteralPath $index)) {
    Write-Host "La publicación no dejó los archivos esperados en '$Destino'." -ForegroundColor Red
    exit 1
}

Write-Host "3/4 Iniciando el servicio '$NombreServicio'..." -ForegroundColor Cyan
Start-Service -Name $NombreServicio
$servicio = Get-Service -Name $NombreServicio
$servicio.WaitForStatus("Running", [TimeSpan]::FromSeconds(30))

Write-Host "4/4 Verificando salud de la API..." -ForegroundColor Cyan
$salud = $null
for ($intento = 1; $intento -le 60; $intento++) {
    try {
        $salud = Invoke-RestMethod -Uri "http://127.0.0.1:$PuertoHttpLocal/api/salud" -TimeoutSec 2
        break
    }
    catch {
        Start-Sleep -Milliseconds 500
    }
}

if (-not $salud) {
    Write-Host "El servicio está iniciado pero la API no respondió en 30 segundos." -ForegroundColor Red
    Write-Host "Revise los logs en '$CarpetaDatos\logs' y el Visor de eventos de Windows." -ForegroundColor Yellow
    Get-Service -Name $NombreServicio | Format-List Name, Status, StartType
    exit 1
}

$urlHttps = "https://${env:COMPUTERNAME}:$puertoHttps"
Write-Host ""
Write-Host "Actualización completada sin tocar certificados ni configuración de Android." -ForegroundColor Green
Write-Host "  Servicio: $NombreServicio ($((Get-Service -Name $NombreServicio).Status))" -ForegroundColor Green
Write-Host "  Salud local: $($salud | ConvertTo-Json -Compress)" -ForegroundColor Green
Write-Host "  PWA / API HTTPS: $urlHttps (misma URL y mismo certificado que antes)" -ForegroundColor Green
Write-Host ""
Write-Host "No ejecute nuevo-certificado-local.ps1 ni instalar-servicio.ps1 para actualizar." -ForegroundColor Cyan
Write-Host "En Android solo recargue/cierre y vuelva a abrir la PWA para que el Service Worker tome la nueva versión." -ForegroundColor Cyan
