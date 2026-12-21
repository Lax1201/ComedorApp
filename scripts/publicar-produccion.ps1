[CmdletBinding()]
param(
    [string]$Destino = "C:\Comedor\publicado",
    [string]$Configuracion = "Release"
)

$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }
$raiz = Split-Path -Parent $PSScriptRoot
$pwa = Join-Path $raiz "src\Comedor.Pwa"
$apiProyecto = Join-Path $raiz "src\Comedor.Api\Comedor.Api.csproj"
$apiDestino = Join-Path $Destino "api"

function Invoke-Comando {
    param([string]$Descripcion, [scriptblock]$Bloque)
    Write-Host $Descripcion -ForegroundColor Cyan
    & $Bloque
    if ($LASTEXITCODE -ne 0) {
        throw "Falló: $Descripcion (código $LASTEXITCODE)"
    }
}

if (-not (Get-Command node -ErrorAction SilentlyContinue) -or -not (Get-Command npm -ErrorAction SilentlyContinue)) {
    Write-Host "Node.js y npm son necesarios para publicar la PWA." -ForegroundColor Red
    exit 1
}

Write-Host "1/3 Compilando la PWA..." -ForegroundColor Cyan
Push-Location $pwa
try {
    Invoke-Comando "Instalando dependencias de la PWA..." { & npm ci --no-audit --no-fund }
    Invoke-Comando "Compilando PWA (TypeScript estricto + Vite)..." { & npm run build }
}
finally {
    Pop-Location
}

Write-Host "2/3 Publicando la API (win-x64, self-contained)..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $apiDestino | Out-Null
Invoke-Comando "dotnet publish..." {
    & dotnet publish $apiProyecto -c $Configuracion -r win-x64 --self-contained true --nologo -o $apiDestino
}

Write-Host "3/3 Copiando la PWA a wwwroot..." -ForegroundColor Cyan
$wwwroot = Join-Path $apiDestino "wwwroot"
if (Test-Path -LiteralPath $wwwroot) {
    Remove-Item -LiteralPath $wwwroot -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $wwwroot | Out-Null
Copy-Item -Path (Join-Path $pwa "dist\*") -Destination $wwwroot -Recurse -Force

if (-not (Test-Path -LiteralPath (Join-Path $wwwroot "index.html"))) {
    throw "La PWA no se copió correctamente a $wwwroot."
}

Write-Host ""
Write-Host "Publicación de producción completada." -ForegroundColor Green
Write-Host "  API:    $(Join-Path $apiDestino 'Comedor.Api.exe')"
Write-Host "  PWA:    $(Join-Path $wwwroot 'index.html')"
Write-Host ""
if (Get-Service -Name ComedorApi -ErrorAction SilentlyContinue) {
    Write-Host "El servicio ComedorApi ya existe. Para publicar y reiniciar sin tocar certificados ejecute como administrador:" -ForegroundColor Cyan
    Write-Host "  powershell -ExecutionPolicy Bypass -File scripts\publicar-y-reiniciar.ps1"
}
else {
    Write-Host "Siguientes pasos:" -ForegroundColor Cyan
    Write-Host "  1. Ejecute scripts\nuevo-certificado-local.ps1 como administrador (una vez)."
    Write-Host "  2. Ejecute scripts\instalar-servicio.ps1 como administrador."
    Write-Host "  3. Instale la CA y abra la PWA desde el Android con la URL HTTPS indicada."
}
