[CmdletBinding()]
param(
    [string]$RutaPublicada = "C:\Comedor\publicado\api",
    [string]$NombreServicio = "ComedorApi",
    [string]$Cuenta,
    [string]$Password,
    [string]$CarpetaDatos = "C:\ProgramData\Comedor",
    [int]$PuertoHttpLocal = 5080,
    [int]$PuertoHttps = 5081,
    [string]$Pin,
    [switch]$Quitar
)

$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }
$nombreReglaFirewall = "Comedor API HTTPS ($NombreServicio)"

function Test-EsAdministrador {
    $identidad = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identidad)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Mostrar-AyudaImpresoraServicio {
    Write-Host ""
    Write-Host "Si la impresora no aparece para el servicio:" -ForegroundColor Yellow
    Write-Host "  Las impresoras instaladas solo para un usuario no son visibles para LocalSystem."
    Write-Host "  Instale la AON PR-200 para todos los usuarios o use -Cuenta con la cuenta que la instaló."
    Write-Host "  Compruebe como administrador:"
    Write-Host "    Get-Printer | Format-Table Name, DriverName, PortName"
    Write-Host "  Revise también que esté encendida, con papel y por USB."
    Write-Host ""
}

function Convertir-SecureStringATexto {
    param([Security.SecureString]$Segura)
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($Segura)
    try {
        return [Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr)
    }
    finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }
}

function Esperar-Salud {
    for ($intento = 1; $intento -le 40; $intento++) {
        try {
            $salud = Invoke-RestMethod -Uri "http://127.0.0.1:$PuertoHttpLocal/api/salud" -TimeoutSec 2
            return $salud
        }
        catch {
            Start-Sleep -Milliseconds 750
        }
    }

    return $null
}

if (-not (Test-EsAdministrador)) {
    Write-Host "Este script necesita una consola de PowerShell ejecutada como administrador." -ForegroundColor Red
    exit 1
}

if ($Quitar) {
    $servicio = Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue
    if ($servicio) {
        Write-Host "Deteniendo y eliminando el servicio '$NombreServicio'..." -ForegroundColor Cyan
        if ($servicio.Status -ne "Stopped") {
            Stop-Service -Name $NombreServicio -Force
            Start-Sleep -Seconds 2
        }

        & sc.exe delete $NombreServicio | Out-Host
    }
    else {
        Write-Host "El servicio '$NombreServicio' no existe."
    }

    Get-NetFirewallRule -DisplayName $nombreReglaFirewall -ErrorAction SilentlyContinue |
        Remove-NetFirewallRule -ErrorAction SilentlyContinue

    Write-Host "Servicio y regla de firewall eliminados. Los datos en '$CarpetaDatos' se conservan." -ForegroundColor Green
    exit 0
}

$exe = Join-Path $RutaPublicada "Comedor.Api.exe"
$index = Join-Path $RutaPublicada "wwwroot\index.html"
$configHttps = Join-Path $CarpetaDatos "config\https.json"

if (-not (Test-Path -LiteralPath $exe)) {
    Write-Host "No se encontró la API publicada en '$exe'." -ForegroundColor Red
    Write-Host "Ejecute primero: powershell -ExecutionPolicy Bypass -File scripts\publicar-produccion.ps1"
    exit 1
}

if (-not (Test-Path -LiteralPath $index)) {
    Write-Host "No se encontró la PWA publicada en '$index'." -ForegroundColor Red
    Write-Host "Vuelva a ejecutar scripts\publicar-produccion.ps1 (compila y copia la PWA)."
    exit 1
}

if (-not (Test-Path -LiteralPath $configHttps)) {
    Write-Host "No existe '$configHttps'." -ForegroundColor Red
    Write-Host "Ejecute primero: powershell -ExecutionPolicy Bypass -File scripts\nuevo-certificado-local.ps1"
    exit 1
}

try {
    $configHttpsJson = Get-Content -LiteralPath $configHttps -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($configHttpsJson.Https.Port) { $PuertoHttps = [int]$configHttpsJson.Https.Port }
    if ($configHttpsJson.Https.HttpLocalPort) { $PuertoHttpLocal = [int]$configHttpsJson.Https.HttpLocalPort }
}
catch {
    Write-Host "No se pudo leer '$configHttps': $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

if (Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue) {
    Write-Host "Ya existe el servicio '$NombreServicio'." -ForegroundColor Yellow
    Write-Host "Para quitarlo: powershell -ExecutionPolicy Bypass -File scripts\instalar-servicio.ps1 -Quitar"
    exit 1
}

New-Item -ItemType Directory -Force -Path $CarpetaDatos | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $CarpetaDatos "config") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $CarpetaDatos "backups") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $CarpetaDatos "logs") | Out-Null

$rutaAdmin = Join-Path $CarpetaDatos "config\admin.json"
if (-not (Test-Path -LiteralPath $rutaAdmin)) {
    if (-not $Pin) {
        $segura1 = Read-Host -AsSecureString "Defina el PIN administrativo (4 a 12 dígitos)"
        $segura2 = Read-Host -AsSecureString "Repita el PIN administrativo"
        $pin1 = Convertir-SecureStringATexto $segura1
        $pin2 = Convertir-SecureStringATexto $segura2
        if ($pin1 -ne $pin2) {
            Write-Host "Los PIN no coinciden. No se instaló el servicio." -ForegroundColor Red
            exit 1
        }
        $Pin = $pin1
    }
    else {
        Write-Host "Advertencia: el PIN se pasó por línea de comandos." -ForegroundColor Yellow
    }

    if ($Pin -notmatch '^\d{4,12}$') {
        Write-Host "El PIN debe tener entre 4 y 12 dígitos." -ForegroundColor Red
        exit 1
    }

    $jsonAdmin = @{ Admin = @{ PinInicial = $Pin } } | ConvertTo-Json -Depth 4
    [IO.File]::WriteAllText($rutaAdmin, $jsonAdmin, (New-Object System.Text.UTF8Encoding($false)))
    if (Test-EsAdministrador) {
        & icacls $rutaAdmin /inheritance:r /grant:r "*S-1-5-32-544:F" "*S-1-5-18:R" 2>$null | Out-Null
    }
    Write-Host "PIN inicial guardado en '$rutaAdmin'." -ForegroundColor Green
}
else {
    Write-Host "Ya existe '$rutaAdmin'; se conserva. (El PIN inicial solo se usa si la base no tiene PIN)." -ForegroundColor Yellow
}

foreach ($carpeta in @((Join-Path $CarpetaDatos "config"), (Join-Path $CarpetaDatos "certs"))) {
    if (Test-Path -LiteralPath $carpeta) {
        & icacls $carpeta /inheritance:r /grant:r "*S-1-5-32-544:(OI)(CI)F" "*S-1-5-18:(OI)(CI)F" 2>$null | Out-Null
    }
}

Write-Host "Registrando el servicio '$NombreServicio'..." -ForegroundColor Cyan
$parametrosServicio = @{
    Name = $NombreServicio
    BinaryPathName = "`"$exe`""
    DisplayName = "Comedor API"
    Description = "API y PWA del comedor. Datos en $CarpetaDatos."
    StartupType = "Automatic"
}

if ($Cuenta) {
    if (-not $Password) {
        $credencial = Get-Credential -UserName $Cuenta -Message "Contraseña de la cuenta del servicio"
        if (-not $credencial) {
            Write-Host "Cancelado." -ForegroundColor Yellow
            exit 1
        }
    }
    else {
        $segura = ConvertTo-SecureString $Password -AsPlainText -Force
        $credencial = New-Object System.Management.Automation.PSCredential($Cuenta, $segura)
        Write-Host "Advertencia: la contraseña se pasó por línea de comandos." -ForegroundColor Yellow
    }

    $parametrosServicio.Credential = $credencial
}

New-Service @parametrosServicio | Out-Null

if ($Cuenta) {
    Write-Host "Dando permisos a la cuenta del servicio..." -ForegroundColor Cyan
    & icacls $CarpetaDatos /grant "${Cuenta}:(OI)(CI)M" 2>$null | Out-Null
    & icacls (Join-Path $CarpetaDatos "config") /grant "${Cuenta}:(OI)(CI)R" 2>$null | Out-Null
    & icacls (Join-Path $CarpetaDatos "certs") /grant "${Cuenta}:(OI)(CI)R" 2>$null | Out-Null
    & icacls $RutaPublicada /grant "${Cuenta}:(OI)(CI)RX" 2>$null | Out-Null
    $pfx = $configHttpsJson.Https.PfxPath
    foreach ($archivo in @($rutaAdmin, $pfx)) {
        if ($archivo -and (Test-Path -LiteralPath $archivo)) {
            & icacls $archivo /grant "${Cuenta}:R" 2>$null | Out-Null
        }
    }
    Write-Host "La cuenta debe tener el derecho 'Iniciar sesión como servicio' (secpol.msc)." -ForegroundColor Yellow
}

& sc.exe failure $NombreServicio reset= 86400 actions= restart/5000/restart/15000/none/0 | Out-Null
if ($LASTEXITCODE -ne 0) {
    Write-Host "Advertencia: no se configuraron acciones de recuperación del servicio." -ForegroundColor Yellow
}

Write-Host "Creando regla de firewall para el puerto HTTPS $PuertoHttps (solo red local)..." -ForegroundColor Cyan
try {
    Get-NetFirewallRule -DisplayName $nombreReglaFirewall -ErrorAction SilentlyContinue |
        Remove-NetFirewallRule -ErrorAction SilentlyContinue
    New-NetFirewallRule `
        -DisplayName $nombreReglaFirewall `
        -Direction Inbound `
        -Action Allow `
        -Protocol TCP `
        -LocalPort $PuertoHttps `
        -RemoteAddress LocalSubnet `
        -Profile Any `
        -Description "API del comedor, solo desde la red local." | Out-Null
}
catch {
    Write-Host "No se pudo crear la regla de firewall automáticamente: $($_.Exception.Message)" -ForegroundColor Yellow
    Write-Host "Cree manualmente una regla de entrada TCP $PuertoHttps limitada a la subred local."
}

Write-Host "Iniciando el servicio..." -ForegroundColor Cyan
try {
    Start-Service -Name $NombreServicio
}
catch {
    Write-Host "El servicio no pudo iniciarse: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host "Revise el Visor de eventos, los logs en '$CarpetaDatos\logs' y los permisos de la cuenta."
    Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue | Format-List Name, Status, StartType
    Write-Host "Para quitar el servicio: powershell -ExecutionPolicy Bypass -File scripts\instalar-servicio.ps1 -Quitar"
    exit 1
}

$salud = Esperar-Salud
if (-not $salud) {
    Write-Host "El servicio no respondió en 30 segundos." -ForegroundColor Red
    Get-Service -Name $NombreServicio | Format-List Name, Status, StartType
    Write-Host "Revise los logs: $CarpetaDatos\logs"
    Write-Host "Y el Visor de eventos de Windows, registro Aplicación."
    exit 1
}

Write-Host "Servicio iniciado. Salud: $($salud | ConvertTo-Json -Compress)" -ForegroundColor Green

try {
    $estado = Invoke-RestMethod -Uri "http://127.0.0.1:$PuertoHttpLocal/api/impresion/estado" -TimeoutSec 10
    Write-Host "Impresora: $($estado.salud.estado) · $($estado.salud.detalle)"
    if ($estado.salud.estado -eq "NoEncontrada" -or $estado.salud.estado -eq "NoDisponible") {
        Mostrar-AyudaImpresoraServicio
    }
}
catch {
    Write-Host "El servicio responde, pero no se pudo consultar la impresora: $($_.Exception.Message)" -ForegroundColor Yellow
}

$nombreEquipo = $env:COMPUTERNAME
Write-Host ""
Write-Host "Instalación completada." -ForegroundColor Green
Write-Host "  PWA / API HTTPS: https://${nombreEquipo}:$PuertoHttps"
Write-Host "  Diagnóstico local: http://127.0.0.1:$PuertoHttpLocal/api/salud"
Write-Host "  Datos: $CarpetaDatos"
Write-Host "  Logs: $(Join-Path $CarpetaDatos 'logs')"
Write-Host ""
Write-Host "Instale la CA '$CarpetaDatos\certs\ca-comedor.cer' en el Android y abra la URL HTTPS."
Write-Host "Para quitar el servicio: powershell -ExecutionPolicy Bypass -File scripts\instalar-servicio.ps1 -Quitar"
