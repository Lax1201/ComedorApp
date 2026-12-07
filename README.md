# ComedorApp — Fase 1: impresión USB (AON PR-200)

Sistema de comandas para un comedor. Esta fase implementa y entrega **solo el mecanismo de
impresión**: generación ESC/POS, transportes, monitor de trabajos, herramienta de calibración
física y una API mínima de prueba. No incluye base de datos, comandas, pagos, reportes ni PWA;
eso corresponde a la Fase 2 y posteriores.

La especificación completa está en `docs/especificacion-tecnica.md` (v1.1).

## Requisitos

- Windows (la impresora se conecta a la laptop servidor).
- SDK de .NET 10 (`dotnet --version` debe empezar con `10.`).
- La impresora AON PR-200 conectada por USB para las pruebas físicas.
- Para publicar self-contained y probar como servicio: conexión a NuGet la primera vez y
  PowerShell como administrador para el servicio.

## Estructura

```text
ComedorApp/
├── src/
│   ├── Comedor.Printing/        biblioteca net10.0 (ESC/POS, transportes, monitor)
│   ├── Comedor.PrintSpike/      consola de calibración
│   └── Comedor.Api/             API mínima ASP.NET Core 10 (solo pruebas)
├── tests/
│   └── Comedor.Printing.Tests/  xUnit, sin hardware
├── scripts/
│   ├── publicar.ps1
│   └── probar-como-servicio.ps1
├── docs/
│   ├── especificacion-tecnica.md
│   ├── calibracion-impresora.md  ← la persona llena esto
│   └── decisiones.md
└── ComedorApp.sln
```

## Compilar y probar

```powershell
dotnet restore ComedorApp.sln
dotnet build ComedorApp.sln -c Release
dotnet test ComedorApp.sln -c Release
```

Resultado esperado de la Fase 1: **47 pruebas correctas, 0 errores**.

## Configuración

La sección `Printing` de `src/Comedor.Api/appsettings.json` es la única fuente de
configuración:

```json
"Printing": {
  "Transport": "WindowsSpooler",
  "PrinterName": "AON PR-200",
  "Columns": 48,
  "CodePage": { "EscTId": 19, "EncodingName": "ibm858" },
  "EnableCut": true,
  "CutCommandHex": "1D 56 42 03",
  "FeedLinesBeforeCut": 4,
  "JobTimeoutSeconds": 30,
  "HealthPollSeconds": 5,
  "StoreName": "Nombre del comedor",
  "DumpDirectory": "C:\\ProgramData\\Comedor\\print-dumps",
  "EnableTestEndpoints": true
}
```

Los valores `Columns`, `CodePage`, `EnableCut` y `CutCommandHex` son **supuestos iniciales**
que se confirman con la impresora física. No edite la especificación; registre los valores
finales en `docs/calibracion-impresora.md` y, si hay desviaciones, en `docs/decisiones.md`.

`Transport` acepta `WindowsSpooler` (producción), `File` (desarrollo, escribe volcados) y
`Fake` (pruebas en memoria). En la Fase 1 los endpoints de prueba están habilitados; en la
Fase 2 deben apagarse por defecto y protegerse con PIN.

## Herramienta de calibración

Desde la raíz del repositorio:

```powershell
dotnet run --project src/Comedor.PrintSpike -- listar
dotnet run --project src/Comedor.PrintSpike -- texto
dotnet run --project src/Comedor.PrintSpike -- acentos
dotnet run --project src/Comedor.PrintSpike -- ancho
dotnet run --project src/Comedor.PrintSpike -- formato
dotnet run --project src/Comedor.PrintSpike -- corte
dotnet run --project src/Comedor.PrintSpike -- estado
dotnet run --project src/Comedor.PrintSpike -- ticket
dotnet run --project src/Comedor.PrintSpike -- reimpresion
dotnet run --project src/Comedor.PrintSpike -- bidireccional
```

Cualquier comando de impresión acepta `--impresora "NOMBRE EXACTO"`. El procedimiento
completo, con casillas para anotar resultados, está en `docs/calibracion-impresora.md`.

## API de prueba

```powershell
dotnet run --project src/Comedor.Api
```

Escucha en `http://0.0.0.0:5080` (solo HTTP en esta fase).

- `GET /api/salud`
- `GET /api/impresion/estado`
- `GET /api/impresion/impresoras` (solo WindowsSpooler)
- `POST /api/impresion/prueba` con `{ "tipo": "ticket" }` y otros tipos de calibración
- `GET /api/impresion/prueba/{idPrueba}`

Los envíos se serializan y el seguimiento del trabajo corre en segundo plano. Se conservan
las últimas 50 pruebas en memoria. La API no tiene base de datos todavía.

## Publicar y probar como servicio

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1
powershell -ExecutionPolicy Bypass -File scripts\probar-como-servicio.ps1
# ...
powershell -ExecutionPolicy Bypass -File scripts\probar-como-servicio.ps1 -Quitar
```

El servicio temporal se llama `ComedorApiPrueba` y corre como `LocalSystem` por defecto. Si la
impresora está instalada solo para un usuario, el servicio no la verá; el script lo explica y
ofrece instalar para todos los usuarios o usar `-Cuenta`.

## Pruebas sin hardware

```powershell
dotnet test tests/Comedor.Printing.Tests/Comedor.Printing.Tests.csproj -c Release
```

Cubren bytes ESC/POS, ajuste de líneas, dos columnas, code page, sustitución de caracteres,
ticket de cocina sin precios por línea, reimpresión, los escenarios del monitor 5.4/5.5,
reintentos solo antes de crear el job, ausencia de reenvíos tras la aceptación y los archivos
de `FileTransport`.

## Estado

Fase 1 implementada y probada automáticamente. **El cierre requiere la prueba física** de la
PR-200 y devolver `docs/calibracion-impresora.md` lleno. Hasta entonces no se inicia la Fase 2.
