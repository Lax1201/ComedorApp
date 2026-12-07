[CmdletBinding()]
param(
    [string]$Destino = "C:\Comedor\publicado",
    [string]$Configuracion = "Release"
)

$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }
$raiz = Split-Path -Parent $PSScriptRoot

function Invoke-Publicacion {
    param(
        [string]$Proyecto,
        [string]$Salida
    )

    Write-Host "Publicando $Proyecto -> $Salida" -ForegroundColor Cyan
    & dotnet publish $Proyecto -c $Configuracion -r win-x64 --self-contained true --nologo -o $Salida
    if ($LASTEXITCODE -ne 0) {
        throw "Falló 'dotnet publish' para $Proyecto (código $LASTEXITCODE)."
    }
}

try {
    New-Item -ItemType Directory -Force -Path $Destino | Out-Null
    $apiDestino = Join-Path $Destino "api"
    $spikeDestino = Join-Path $Destino "spike"
    New-Item -ItemType Directory -Force -Path $apiDestino | Out-Null
    New-Item -ItemType Directory -Force -Path $spikeDestino | Out-Null

    Invoke-Publicacion `
        -Proyecto (Join-Path $raiz "src\Comedor.Api\Comedor.Api.csproj") `
        -Salida $apiDestino

    Invoke-Publicacion `
        -Proyecto (Join-Path $raiz "src\Comedor.PrintSpike\Comedor.PrintSpike.csproj") `
        -Salida $spikeDestino

    Write-Host ""
    Write-Host "Publicación completada." -ForegroundColor Green
    Write-Host "  API:    $(Join-Path $apiDestino 'Comedor.Api.exe')"
    Write-Host "  Spike:  $(Join-Path $spikeDestino 'Comedor.PrintSpike.exe')"
    Write-Host "  Config: $(Join-Path $apiDestino 'appsettings.json')"
    Write-Host ""
    Write-Host "Edite Printing:PrinterName y los valores calibrados en el appsettings.json publicado,"
    Write-Host "o vuelva a publicar después de ajustar src\Comedor.Api\appsettings.json."
}
catch {
    Write-Host ""
    Write-Host "No se pudo publicar: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host "Si el error es de acceso, ejecute PowerShell como administrador o use -Destino con una carpeta permitida."
    exit 1
}
