[CmdletBinding()]
param(
    [string]$Archivo,
    [string]$Destino = "C:\ProgramData\Comedor\dev"
)

$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

$fixture = Join-Path (Split-Path -Parent $PSScriptRoot) "tests\Comedor.Api.Tests\Fixtures\comedor-20261220.db"
$origen = if ([string]::IsNullOrWhiteSpace($Archivo)) { $fixture } else { $Archivo }
$usandoFixture = [string]::IsNullOrWhiteSpace($Archivo)

if (-not (Test-Path -LiteralPath $origen)) {
    Write-Host "No se encontró el archivo de origen: $origen" -ForegroundColor Red
    exit 1
}

$origen = (Resolve-Path -LiteralPath $origen).Path
$destinoDb = Join-Path $Destino "comedor.db"

try {
    $flujo = [IO.File]::OpenRead($origen)
    try {
        $cabecera = New-Object byte[] 16
        $leidos = $flujo.Read($cabecera, 0, 16)
    }
    finally {
        $flujo.Dispose()
    }

    if ($leidos -lt 16 -or [Text.Encoding]::ASCII.GetString($cabecera[0..15]) -ne "SQLite format 3`0") {
        Write-Host "El archivo indicado no parece una base de datos SQLite válida: $origen" -ForegroundColor Red
        exit 1
    }
}
catch {
    Write-Host "No se pudo leer el archivo de origen '$origen': $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

New-Item -ItemType Directory -Force -Path $Destino | Out-Null

if (Test-Path -LiteralPath $destinoDb) {
    $sello = Get-Date -Format "yyyyMMdd-HHmmss"
    $respaldo = "$destinoDb.bak-$sello"
    try {
        Copy-Item -LiteralPath $destinoDb -Destination $respaldo -Force
        foreach ($sufijo in @("-wal", "-shm")) {
            $origenLateral = "$destinoDb$sufijo"
            if (Test-Path -LiteralPath $origenLateral) {
                Copy-Item -LiteralPath $origenLateral -Destination "$respaldo$sufijo" -Force
            }
        }
    }
    catch {
        Write-Host "No se pudo respaldar la base de desarrollo existente. Detenga la API (dotnet run) e intente de nuevo." -ForegroundColor Red
        Write-Host $_.Exception.Message -ForegroundColor Red
        exit 1
    }

    Write-Host "Respaldo de la base de desarrollo anterior: $respaldo" -ForegroundColor Yellow
}

foreach ($sufijo in @("-wal", "-shm")) {
    Remove-Item -LiteralPath "$destinoDb$sufijo" -Force -ErrorAction SilentlyContinue
}

try {
    Copy-Item -LiteralPath $origen -Destination $destinoDb -Force
}
catch {
    Write-Host "No se pudo copiar la base de datos a '$destinoDb'. Verifique que la API de desarrollo esté detenida." -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
}

foreach ($sufijo in @("-wal", "-shm")) {
    Remove-Item -LiteralPath "$destinoDb$sufijo" -Force -ErrorAction SilentlyContinue
}

Write-Host "Base de datos de desarrollo preparada en: $destinoDb" -ForegroundColor Green
Write-Host "Origen: $origen"
if ($usandoFixture) {
    Write-Host "Fixture saneado: el PIN administrativo es 2468." -ForegroundColor Cyan
}
else {
    Write-Host "Backup indicado: se conserva el PIN administrativo real existente." -ForegroundColor Cyan
}

Write-Host ""
Write-Host "Siguientes pasos:" -ForegroundColor Cyan
Write-Host "  1. Detenga cualquier API de desarrollo que estuviera corriendo."
Write-Host "  2. Ejecute: dotnet run --project src\Comedor.Api"
Write-Host "  3. Al arrancar se aplican automáticamente las migraciones pendientes sobre la copia."
