[CmdletBinding()]
param(
    [switch]$Quitar,
    [string]$Cuenta,
    [string]$Password,
    [string]$RutaPublicada = "C:\Comedor\publicado\api",
    [int]$SegundosEspera = 60
)

$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }
$NombreServicio = "ComedorApiPrueba"
$BaseUrl = "http://127.0.0.1:5080"

function Test-EsAdministrador {
    $identidad = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identidad)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Mostrar-AyudaImpresoraServicio {
    Write-Host ""
    Write-Host "IMPORTANTE: el servicio no ve la impresora" -ForegroundColor Yellow
    Write-Host "Los servicios de Windows que corren como LocalSystem no ven las impresoras instaladas"
    Write-Host "solo para un usuario. Si la impresión funciona desde la consola pero no como servicio,"
    Write-Host "es casi seguro que la PR-200 está instalada únicamente para su usuario."
    Write-Host ""
    Write-Host "Qué hacer:"
    Write-Host "  1. Instale la AON PR-200 para todos los usuarios (como administrador, con el driver"
    Write-Host "     del fabricante y la opción de instalar para todo el equipo, no solo para su cuenta)."
    Write-Host "  2. Verifique el nombre exacto como administrador:"
    Write-Host "       Get-Printer | Format-Table Name, DriverName, PortName"
    Write-Host "  3. Confirme que la impresora está encendida, con papel y conectada por USB."
    Write-Host "  4. Si no es posible instalarla para todos, ejecute el servicio con la cuenta que la instaló:"
    Write-Host "       powershell -ExecutionPolicy Bypass -File scripts\probar-como-servicio.ps1 -Cuenta 'EQUIPO\usuario'"
    Write-Host "     (se le pedirá la contraseña; no la escriba en el comando si puede evitarlo)."
    Write-Host "  5. Revise el Visor de eventos de Windows, registro Aplicación, para ver el error de la API."
    Write-Host ""
}

if (-not (Test-EsAdministrador)) {
    Write-Host "Este script necesita una consola de PowerShell ejecutada como administrador." -ForegroundColor Red
    Write-Host "Cierre esta ventana, abra PowerShell con 'Ejecutar como administrador' y vuelva a intentarlo."
    exit 1
}

if ($Quitar) {
    $servicio = Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue
    if (-not $servicio) {
        Write-Host "El servicio '$NombreServicio' no existe. Nada que quitar."
        exit 0
    }

    Write-Host "Deteniendo el servicio '$NombreServicio'..." -ForegroundColor Cyan
    if ($servicio.Status -ne "Stopped") {
        Stop-Service -Name $NombreServicio -Force
        Start-Sleep -Seconds 2
    }

    Write-Host "Eliminando el servicio '$NombreServicio'..." -ForegroundColor Cyan
    & sc.exe delete $NombreServicio | Out-Host
    if ($LASTEXITCODE -ne 0) {
        Write-Host "No se pudo eliminar el servicio. Cierre servicios.msc y vuelva a intentarlo." -ForegroundColor Red
        exit 1
    }

    Write-Host "Servicio de prueba eliminado." -ForegroundColor Green
    exit 0
}

$exe = Join-Path $RutaPublicada "Comedor.Api.exe"
if (-not (Test-Path -LiteralPath $exe)) {
    Write-Host "No se encontró la API publicada en '$exe'." -ForegroundColor Red
    Write-Host "Ejecute primero: powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1"
    exit 1
}

if (Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue) {
    Write-Host "Ya existe el servicio '$NombreServicio'." -ForegroundColor Yellow
    Write-Host "Para quitarlo: powershell -ExecutionPolicy Bypass -File scripts\probar-como-servicio.ps1 -Quitar"
    exit 1
}

Write-Host "Registrando el servicio temporal '$NombreServicio'..." -ForegroundColor Cyan
New-Service `
    -Name $NombreServicio `
    -BinaryPathName "`"$exe`"" `
    -DisplayName "Comedor API (prueba Fase 1)" `
    -Description "Servicio temporal para probar la impresion de la Fase 1. Quitar con probar-como-servicio.ps1 -Quitar." `
    -StartupType Manual | Out-Null

if ($Cuenta) {
    if (-not $Password) {
        $credencial = Get-Credential -UserName $Cuenta -Message "Contraseña de la cuenta del servicio ComedorApiPrueba"
        if (-not $credencial) {
            Write-Host "Cancelado. Eliminando el servicio recién creado..." -ForegroundColor Yellow
            & sc.exe delete $NombreServicio | Out-Host
            exit 1
        }

        $Cuenta = $credencial.UserName
        $Password = $credencial.GetNetworkCredential().Password
    }
    else {
        Write-Host "Advertencia: la contraseña se pasó por la línea de comandos y puede quedar en el historial." -ForegroundColor Yellow
    }

    Write-Host "Configurando la cuenta del servicio: $Cuenta" -ForegroundColor Cyan
    & sc.exe config $NombreServicio obj= $Cuenta password= $Password | Out-Host
    if ($LASTEXITCODE -ne 0) {
        Write-Host "No se pudo configurar la cuenta. Eliminando el servicio temporal..." -ForegroundColor Red
        & sc.exe delete $NombreServicio | Out-Host
        exit 1
    }
}
else {
    Write-Host "Cuenta del servicio: LocalSystem (predeterminada)." -ForegroundColor Cyan
}

try {
    Write-Host "Iniciando el servicio..." -ForegroundColor Cyan
    Start-Service -Name $NombreServicio

    Write-Host "Esperando a que responda GET /api/salud..."
    $salud = $null
    for ($intento = 1; $intento -le 30; $intento++) {
        try {
            $salud = Invoke-RestMethod -Uri "$BaseUrl/api/salud" -TimeoutSec 2
            break
        }
        catch {
            Start-Sleep -Seconds 1
        }
    }

    if (-not $salud) {
        Write-Host "La API no respondió en 30 segundos." -ForegroundColor Red
        Get-Service -Name $NombreServicio | Format-List Name, Status, StartType
        Mostrar-AyudaImpresoraServicio
        Write-Host "Revise también que el puerto 5080 no esté ocupado y el Visor de eventos."
        Write-Host "Para quitar el servicio: powershell -ExecutionPolicy Bypass -File scripts\probar-como-servicio.ps1 -Quitar"
        exit 1
    }

    Write-Host "Salud de la API: $($salud | ConvertTo-Json -Compress)" -ForegroundColor Green

    $estado = Invoke-RestMethod -Uri "$BaseUrl/api/impresion/estado" -TimeoutSec 10
    Write-Host ""
    Write-Host "Estado de impresión desde el servicio:"
    Write-Host ($estado | ConvertTo-Json -Depth 5)
    Write-Host ""

    if ($estado.salud.estado -eq "NoEncontrada" -or $estado.salud.estado -eq "NoDisponible") {
        Mostrar-AyudaImpresoraServicio
    }

    Write-Host "Enviando POST /api/impresion/prueba con tipo 'ticket'..." -ForegroundColor Cyan
    $cuerpo = @{ tipo = "ticket" } | ConvertTo-Json
    try {
        $enviado = Invoke-RestMethod `
            -Method Post `
            -Uri "$BaseUrl/api/impresion/prueba" `
            -ContentType "application/json" `
            -Body $cuerpo `
            -TimeoutSec 30
    }
    catch {
        Write-Host "No se pudo enviar la prueba." -ForegroundColor Red
        Write-Host $_.Exception.Message
        if ($_.ErrorDetails.Message) {
            Write-Host $_.ErrorDetails.Message
        }

        Mostrar-AyudaImpresoraServicio
        exit 1
    }

    Write-Host "Respuesta: $($enviado | ConvertTo-Json -Compress)" -ForegroundColor Green

    Write-Host "Esperando el resultado del monitor (máx. $SegundosEspera s)..."
    $resultado = $null
    $ultimoEstado = $null
    for ($intento = 1; $intento -le $SegundosEspera; $intento++) {
        Start-Sleep -Seconds 1
        try {
            $resultado = Invoke-RestMethod -Uri "$BaseUrl/api/impresion/prueba/$($enviado.idPrueba)" -TimeoutSec 10
        }
        catch {
            Write-Host "No se pudo consultar el estado de la prueba: $($_.Exception.Message)" -ForegroundColor Yellow
            continue
        }

        if ($resultado.estado -ne $ultimoEstado) {
            Write-Host "  Estado: $($resultado.estado)"
            $ultimoEstado = $resultado.estado
        }

        if ($resultado.estado -ne "ENVIADO") {
            break
        }
    }

    Write-Host ""
    if ($resultado) {
        Write-Host "Resultado final de la prueba:" -ForegroundColor Cyan
        Write-Host ($resultado | ConvertTo-Json -Depth 5)
        Write-Host ""
        if ($resultado.estado -eq "VERIFICADO") {
            Write-Host "La API como servicio completó la prueba sin errores detectables." -ForegroundColor Green
        }
        elseif ($resultado.estado -eq "ERROR") {
            Write-Host "La prueba terminó en ERROR. Revise el mensaje y la impresora; el monitor no reenviará automáticamente." -ForegroundColor Yellow
        }
        elseif ($resultado.estado -eq "RESULTADO_INCIERTO") {
            Write-Host "La prueba terminó en RESULTADO_INCIERTO. Revise la impresora y el ticket físico antes de reimprimir." -ForegroundColor Yellow
        }
        else {
            Write-Host "La prueba no terminó dentro de $SegundosEspera s. Consulte /api/impresion/prueba/$($enviado.idPrueba) más tarde." -ForegroundColor Yellow
        }
    }
    else {
        Write-Host "No se obtuvo resultado de la prueba." -ForegroundColor Red
    }

    Write-Host ""
    Write-Host "Recuerde quitar el servicio de prueba cuando termine:"
    Write-Host "  powershell -ExecutionPolicy Bypass -File scripts\probar-como-servicio.ps1 -Quitar"
}
catch {
    Write-Host "Error al probar el servicio: $($_.Exception.Message)" -ForegroundColor Red
    Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue | Format-List Name, Status, StartType
    Mostrar-AyudaImpresoraServicio
    exit 1
}
