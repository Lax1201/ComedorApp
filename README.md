# ComedorApp — sistema de comandas del comedor

Sistema local para registrar comandas, enviarlas a cocina por una **AON PR-200 USB** y
consultar órdenes, pagos y ventas del día. La API y la PWA corren en una laptop Windows; el
personal usa un Android en la misma red Wi-Fi.

**Estado:** Fases 1 y 2 implementadas. La configuración de impresión ya fue validada con la
impresora física y se conserva como definitiva. Queda pendiente la verificación manual en el
Android y en la laptop del negocio (ver `docs/manual-operativo.md`).

La fuente de verdad funcional es `docs/especificacion-tecnica.md` (v1.1). Las decisiones y
desviaciones están en `docs/decisiones.md`.

## Arquitectura

```text
Android (PWA) → HTTPS (red local) → API ASP.NET Core 10 (laptop)
                                      ├── SQLite (WAL)
                                      ├── Cola persistente de impresión
                                      ├── IPrinterTransport → WindowsSpooler → AON PR-200 USB
                                      └── Respaldos, logs y administración con PIN
```

- **`Comedor.Printing`**: ESC/POS, tickets, transportes Windows/File/Fake y monitor de trabajos.
- **`Comedor.Api`**: catálogo, comandas con idempotencia, numeración diaria, pagos, reportes,
  cola persistente, administración con PIN, respaldos y hosting de la PWA.
- **`Comedor.Pwa`**: PWA vanilla TypeScript con Vite, service worker y pantallas de pedido,
  órdenes, ventas y administración.
- **`Comedor.PrintSpike`**: herramienta de diagnóstico de impresión de la Fase 1; se conserva.

## Estructura

```text
ComedorApp/
├── src/
│   ├── Comedor.Printing/
│   ├── Comedor.PrintSpike/
│   ├── Comedor.Api/
│   └── Comedor.Pwa/
├── tests/
│   ├── Comedor.Printing.Tests/
│   └── Comedor.Api.Tests/
├── scripts/
│   ├── publicar-produccion.ps1
│   ├── nuevo-certificado-local.ps1
│   ├── instalar-servicio.ps1
│   ├── respaldar.ps1
│   ├── restaurar.ps1
│   ├── verificar-todo.ps1
│   ├── publicar.ps1            (diagnóstico Fase 1)
│   └── probar-como-servicio.ps1 (diagnóstico Fase 1)
├── docs/
│   ├── especificacion-tecnica.md
│   ├── decisiones.md
│   ├── manual-operativo.md
│   └── calibracion-impresora.md (histórico de Fase 1)
└── ComedorApp.sln
```

## Requisitos

- Windows 10/11 (laptop servidor).
- SDK de .NET 10.
- Node.js 24 y npm (para compilar o desarrollar la PWA).
- La impresora AON PR-200 instalada en Windows, encendida y por USB.
- PowerShell como administrador para certificados y servicio de Windows.

## Desarrollo y pruebas

```powershell
dotnet restore ComedorApp.sln
dotnet build ComedorApp.sln -c Release
dotnet test ComedorApp.sln -c Release
```

Para la PWA:

```powershell
cd src\Comedor.Pwa
npm ci
npm test
npm run build
```

O todo junto:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\verificar-todo.ps1
```

Pruebas actuales: **76 pruebas .NET** (49 de impresión + 27 de API) y **21 pruebas PWA**.

### Ejecutar en desarrollo

Terminal 1:

```powershell
dotnet run --project src/Comedor.Api
```

- API: `http://0.0.0.0:5080`
- Datos de desarrollo: `C:\ProgramData\Comedor\dev\comedor.db`
- PIN de administración de desarrollo: `2468` (solo en `appsettings.Development.json`)
- Catálogo DEMO con precios ficticios; no son precios reales.

Terminal 2:

```powershell
cd src\Comedor.Pwa
npm run dev
```

Abra la URL que muestra Vite. El servidor de desarrollo redirige `/api` a la API local.

## Producción en la laptop del negocio

1. **Publicar** la PWA y la API self-contained:

   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\publicar-produccion.ps1
   ```

   Resultado: `C:\Comedor\publicado\api\` con la API, `wwwroot` y `appsettings.json`.

2. **Generar el certificado HTTPS local** (como administrador, una sola vez):

   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\nuevo-certificado-local.ps1 -Nombre "comedor-laptop" -Ip 192.168.1.50
   ```

   Genere el nombre/IP que usará el Android. El script crea una CA local y un certificado de
   servidor con SAN para el nombre, la IP, `localhost` y `127.0.0.1`, instala la CA en Windows
   y deja la configuración en `C:\ProgramData\Comedor\config\https.json`.

3. **Instalar el servicio** definitivo (como administrador):

   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\instalar-servicio.ps1
   ```

   El script pide el PIN administrativo inicial, registra `ComedorApi` como servicio automático,
   configura recuperación, crea la regla de firewall solo para la subred local y verifica la
   salud de la API.

4. **Instalar la CA en Android**: transfiera
   `C:\ProgramData\Comedor\certs\ca-comedor.cer` y instálela como certificado de CA. Abra la PWA
   con `https://compartido-host:5081` (o la IP incluida en el certificado) y agréguela a la
   pantalla de inicio.

5. **Configurar el catálogo**: la base de producción arranca vacía (el catálogo DEMO solo existe
   en desarrollo). Entre a **Administración** con el PIN y cree categorías, productos, precios y
   platos rápidos antes de empezar a vender.

6. **Respaldos**: el servicio respalda automáticamente todos los días a las 00:30 en
   `C:\ProgramData\Comedor\backups`, conserva 14 versiones y verifica integridad. También puede
   ejecutar `scripts\respaldar.ps1` y restaurar con `scripts\restaurar.ps1`.

La guía completa de operación, instalación en Android, incidentes de impresión, restauración y
verificación manual está en **`docs/manual-operativo.md`**.

## Impresión

La sección `Printing` de `src/Comedor.Api/appsettings.json` contiene la configuración validada
de la impresora. **No modifique esos valores** sin una razón física comprobada. Los endpoints
de prueba de la Fase 1 están apagados por defecto y, si se habilitan, requieren el token
administrativo. La administración incluye una prueba de impresión protegida por PIN.

La cola es persistente, secuencial y no reenvía un trabajo después de que el spooler lo acepta.
Los trabajos que quedan a medias al reiniciar pasan a `RESULTADO_INCIERTO` para revisión humana;
nunca se reimprimen automáticamente. La reimpresión siempre es una acción manual identificada.

## Datos y seguridad

- Base de datos: `C:\ProgramData\Comedor\comedor.db` (SQLite, WAL).
- Respaldos: `C:\ProgramData\Comedor\backups`.
- Logs estructurados con rotación diaria: `C:\ProgramData\Comedor\logs`.
- Certificados y configuración sensible: `C:\ProgramData\Comedor\certs` y `config`.
- El PIN administrativo se guarda con PBKDF2 (sal + SHA-256) y las sesiones duran 30 minutos.
- No hay secretos ni PIN reales en el repositorio. El PIN `2468` solo existe en el entorno de
  desarrollo.

## Documentación

- `docs/manual-operativo.md` — uso diario, incidentes, respaldos, Android, verificación manual.
- `docs/decisiones.md` — decisiones, supuestos, desviaciones y riesgos.
- `docs/especificacion-tecnica.md` — especificación v1.1.
