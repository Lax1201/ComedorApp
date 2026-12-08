[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }
$raiz = Split-Path -Parent $PSScriptRoot
$pwa = Join-Path $raiz "src\Comedor.Pwa"
$fallos = New-Object System.Collections.Generic.List[string]

function Ejecutar-Paso {
    param([string]$Descripcion, [scriptblock]$Bloque)
    Write-Host ""
    Write-Host "== $Descripcion ==" -ForegroundColor Cyan
    try {
        & $Bloque
        if ($LASTEXITCODE -ne 0) {
            throw "codigo $LASTEXITCODE"
        }
    }
    catch {
        $fallos.Add("$Descripcion ($($_.Exception.Message))")
        Write-Host "FALLO: $Descripcion" -ForegroundColor Red
    }
}

Push-Location $raiz
try {
    Ejecutar-Paso "Compilar solucion .NET" {
        & dotnet build ComedorApp.sln -c Release --nologo
    }

    Ejecutar-Paso "Pruebas .NET (Printing + API)" {
        & dotnet test ComedorApp.sln -c Release --no-build --logger "console;verbosity=minimal"
    }

    if (-not (Get-Command node -ErrorAction SilentlyContinue) -or -not (Get-Command npm -ErrorAction SilentlyContinue)) {
        $fallos.Add("Node.js/npm no estan instalados; no se pudieron probar ni compilar la PWA.")
    }
    else {
        Push-Location $pwa
        try {
            Ejecutar-Paso "Instalar dependencias de la PWA" {
                & npm ci --no-audit --no-fund
            }

            Ejecutar-Paso "Pruebas Vitest de la PWA" {
                & npm test
            }

            Ejecutar-Paso "Compilar PWA (TypeScript estricto + Vite)" {
                & npm run build
            }
        }
        finally {
            Pop-Location
        }
    }
}
finally {
    Pop-Location
}

Write-Host ""
if ($fallos.Count -gt 0) {
    Write-Host "RESUMEN: hay $($fallos.Count) fallo(s)." -ForegroundColor Red
    $fallos | ForEach-Object { Write-Host "  - $_" -ForegroundColor Red }
    exit 1
}

Write-Host "RESUMEN: compilacion y todas las pruebas automaticas correctas." -ForegroundColor Green
Write-Host "Pruebas .NET y PWA ejecutadas; revise el detalle arriba."
exit 0
