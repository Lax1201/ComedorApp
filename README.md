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
- **`Comedor.Api`**: catálogo con opciones de preparación obligatorias, comandas con
  idempotencia, numeración diaria, pagos, créditos y abonos, gastos misceláneos, reportes, cola
  persistente, administración con PIN, respaldos y hosting de la PWA.
- **`Comedor.Pwa`**: PWA vanilla TypeScript con Vite, service worker y pantallas de pedido
  (orientación según el sensor en Android, con diseño principal horizontal, tarjetas de producto
  e imágenes), selección de preparación, órdenes, ventas, créditos, gastos y administración.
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

**Para compilar y publicar (equipo de build):**

- Windows 10/11.
- Git for Windows (para clonar el repositorio).
- SDK de .NET 10.
- Node.js 24 LTS y npm.
- PowerShell como administrador para publicar en `C:\Comedor`, generar certificados e instalar el servicio.

**Para la laptop del negocio:**

- Windows 10/11 y la impresora **AON PR-200 instalada para todos los usuarios**, por USB y con driver.
- Una IP reservada por DHCP (o nombre DNS local) para la laptop; el Android debe llegar a ella.
- Un Android con Chrome en la misma red Wi-Fi.
- El resultado publicado es **self-contained**: la laptop no necesita .NET ni Node para ejecutar la aplicación; solo el equipo que compila/publica los necesita.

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

Pruebas actuales: **109 pruebas .NET** (56 de impresión + 53 de API) y **59 pruebas PWA**.

### Actualizar la instalación publicada sin tocar certificados

Para probar en el Android usando la **misma URL HTTPS y el mismo certificado ya instalados**
(puerto de producción, normalmente `https://NOMBRE:5081`), no use `npm run dev` ni `dotnet run`.
Actualice desde el repositorio en la laptop del servidor:

```powershell
# En el servidor, PowerShell como administrador
cd C:\ruta\al\repositorio\ComedorApp
git pull --ff-only origin main
powershell -ExecutionPolicy Bypass -File scripts\publicar-y-reiniciar.ps1
```

El script detiene `ComedorApi`, respalda `comedor.db` antes de arrancar (copia en
`C:\ProgramData\Comedor\backups\pre-actualizacion-<fecha>`), publica la API y la PWA en
`C:\Comedor\publicado`, inicia el servicio y verifica `/api/salud`. Al arrancar, EF Core aplica
automáticamente las migraciones pendientes (por ejemplo `CategoriasSimplesImagenProducto`) y las
registra en `__EFMigrationsHistory`; las ya aplicadas no se repiten. **No** ejecuta
`nuevo-certificado-local.ps1` ni `instalar-servicio.ps1`, y no modifica
`C:\ProgramData\Comedor\config` ni `certs`, por lo que Android no necesita instalar
certificados de nuevo. Si hay una API de desarrollo ocupando el puerto 5080, deténgala antes.
La base de datos, las imágenes y los certificados no viajan por git: solo se actualizan el
código, la API publicada y la PWA; respalde `C:\ProgramData\Comedor\media` aparte de SQLite.

Si el servidor no tiene .NET/Node para publicar desde el repositorio, publique en un equipo de
desarrollo con `scripts\publicar-produccion.ps1` y copie la carpeta `C:\Comedor\publicado`
completa al servidor con el servicio detenido; no copie `C:\ProgramData\Comedor`.

### Datos reales saneados para desarrollo

El repositorio incluye el fixture saneado
`tests/Comedor.Api.Tests/Fixtures/comedor-20261220.db` (209 comandas, 860 líneas, catálogo,
plantillas, créditos y gastos reales, con nombres, notas y motivos anonimizados). El backup
crudo **no** se versiona.

Para preparar la base de desarrollo con ese fixture:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\preparar-datos-dev.ps1
```

- Detenga antes cualquier API de desarrollo (`dotnet run`).
- Copia el fixture a `C:\ProgramData\Comedor\dev\comedor.db`; si ya existe una base de
  desarrollo, guarda una copia `comedor.db.bak-<fecha>` y elimina restos `-wal`/`-shm`.
- El PIN administrativo del fixture es `2468`.
- Para usar un backup crudo propio: `scripts\preparar-datos-dev.ps1 -Archivo "D:\ruta\backup.db"`;
  en ese caso se conserva el PIN real existente en el backup.
- Al arrancar la API se aplican automáticamente las migraciones pendientes. Las imágenes de
  productos se guardan en `C:\ProgramData\Comedor\media\productos` (fuera de SQLite).
- La base de producción (`C:\ProgramData\Comedor\comedor.db`) no se toca; las migraciones se
  aplican sobre la base real solo al actualizar el servicio.
- Para reemplazar intencionalmente una instalación existente por el fixture completo (por
  ejemplo, para pruebas o demostración), ejecute como administrador:
  ```powershell
  powershell -ExecutionPolicy Bypass -File scripts\restaurar.ps1 `
    -Archivo "C:\ruta\al\repositorio\ComedorApp\tests\Comedor.Api.Tests\Fixtures\comedor-20261220.db" -Force
  ```
  El script guarda la base anterior en `C:\ProgramData\Comedor\backups\antes-restaurar-<fecha>`,
  reemplaza `comedor.db` y reinicia el servicio; al arrancar se aplica la migración pendiente.
  Esto **reemplaza** las comandas/productos actuales por los 38 productos (37 activos y Empaque
  inactivo) y 209 comandas del fixture; no afecta certificados ni imágenes.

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

## Instalación en la laptop del negocio (desde cero)

Siga estos pasos en orden. En los pasos marcados como administrador, abra PowerShell con
**Ejecutar como administrador**.

### 1. Clonar el repositorio

```powershell
cd C:\
git clone https://github.com/Lax1201/ComedorApp.git
cd ComedorApp
```

Si el repositorio ya está en la laptop, use esa carpeta. Si no tiene Git, instálelo o descargue
el ZIP del repositorio y extráigalo en `C:\ComedorApp`.

### 2. Instalar la impresora USB para todos los usuarios

Conecte la PR-200 por USB, enciéndala y ponga papel de 80 mm. Instale el driver del fabricante
como administrador. En Windows 10/11:

- **Configuración > Bluetooth y dispositivos > Impresoras y escáneres > Agregar dispositivo**.
  Si no aparece, use **Agregar manualmente > Agregar una impresora local con configuración
  manual > Usar un puerto existente: `USB001`** (o el `USB00x` que se haya creado) y seleccione
  el driver de la AON PR-200.
- También puede instalar una impresora para todo el equipo desde PowerShell elevado, después de
  instalar el driver:

  ```powershell
  # Ver puertos USB y drivers disponibles
  Get-PrinterPort | Where-Object { $_.PortName -like 'USB*' }
  Get-PrinterDriver | Format-Table Name

  # Crear la impresora con el nombre exacto que usa la configuración
  Add-Printer -Name "AON PR-200" -DriverName "NOMBRE EXACTO DEL DRIVER" -PortName "USB001"
  ```

- Verifique que quede instalada para todo el equipo y con el nombre exacto:

  ```powershell
  Get-Printer -Name "AON PR-200" | Format-List Name, DriverName, PortName, PrinterStatus
  ```

- Imprima una **página de prueba de Windows** desde las propiedades de la impresora. Si sale,
  el spooler ya puede usar la PR-200.
- El puerto esperado es `USB00x`. Si solo aparece como `COMx` o no aparece, el transporte
  `WindowsSpooler` actual no podrá usarlo; anótelo y no cambie la configuración de impresión a
  ciegas.
- Si la impresora se instaló **solo para un usuario**, el servicio `LocalSystem` no la verá:
  vuelva a instalarla como administrador para todo el equipo, o use `-Cuenta` al instalar el
  servicio. El nombre de la impresora debe ser `AON PR-200` para coincidir con
  `Printing:PrinterName`.

### 3. Publicar la API y la PWA

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publicar-produccion.ps1
```

- Requiere .NET 10, Node.js 24 y npm. Si la laptop del negocio no tiene Node, publique en otro
  equipo y copie después la carpeta `C:\Comedor\publicado` completa.
- Resultado: `C:\Comedor\publicado\api\` con la API self-contained, `wwwroot` y
  `appsettings.json`.
- Si no puede escribir en `C:\Comedor`, ejecute como administrador o use
  `-Destino "D:\Comedor\publicado"` y ajuste las rutas de los pasos siguientes.

### 4. Generar el certificado HTTPS local

Como administrador:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\nuevo-certificado-local.ps1 `
  -Nombre "comedor-laptop" -Ip 192.168.1.50
```

- Use el **nombre DNS del router** o el nombre de la laptop y la **IP reservada** que usará el
  Android. El certificado incluye el nombre, la IP, `localhost` y `127.0.0.1` en el SAN.
- El script instala la CA en el almacén Raíz de Windows y escribe
  `C:\ProgramData\Comedor\config\https.json`.
- La API escucha HTTPS en el puerto **5081** y HTTP local de diagnóstico en **5080**.
- Si cambia la IP de la laptop, vuelva a generar el certificado (`-Force`) y reinstale la CA en
  el Android. Se recomienda reservar la IP en el router.

### 5. Instalar el servicio de Windows y el firewall

Como administrador:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\instalar-servicio.ps1
```

- Pide el **PIN administrativo inicial**; se guarda con hash PBKDF2, no en texto plano.
- Registra `ComedorApi` como servicio automático, configura recuperación y crea una regla de
  firewall solo para el puerto HTTPS 5081 desde la subred local.
- El servicio corre como `LocalSystem` por defecto. Si la impresora está instalada para un
  usuario, use `-Cuenta "EQUIPO\usuario"` (la cuenta necesita el derecho **Iniciar sesión como
  servicio**) o instálela para todos.
- Verifique:

  ```powershell
  Get-Service ComedorApi
  Invoke-RestMethod http://127.0.0.1:5080/api/salud
  Invoke-RestMethod http://127.0.0.1:5080/api/impresion/estado
  ```

  La salud de la impresora debe ser `Ok` (o el estado coherente que corresponda). Si dice
  `NoEncontrada`, el servicio no ve la impresora; revise el paso 2 y la cuenta del servicio.

### 6. Instalar la CA y la PWA en el Android

1. Transfiera `C:\ProgramData\Comedor\certs\ca-comedor.cer` al Android.
2. Ajustes > Seguridad > Cifrado y credenciales > Instalar un certificado > **Certificado de CA**.
   Acepte la advertencia.
3. Abra Chrome en `https://NOMBRE:5081` o `https://IP:5081`, usando exactamente el nombre/IP
   que incluyó en el certificado. **No use `localhost` desde el Android**: `localhost` sería el
   propio teléfono, y el puerto 5080 está ligado solo al loopback de la laptop.
4. Menú de Chrome > **Agregar a pantalla de inicio**.
5. Si el nombre no resuelve, configure el DNS del router o use la IP reservada; no dependa de
   `.local`/mDNS.

### 7. Configurar el catálogo

La base de producción arranca vacía; el catálogo DEMO solo existe en desarrollo.

1. En la PWA, abra **Administración** e ingrese el PIN definido en el paso 5.
2. Cree categorías, productos, precios, unidades y platos rápidos.
3. Registre una comanda de prueba y verifique la impresión física.

### 8. Respaldos y comprobaciones finales

- El servicio respalda automáticamente todos los días a las 00:30 en
  `C:\ProgramData\Comedor\backups`, conserva 14 versiones y verifica integridad.
- Respaldo manual y restauración:

  ```powershell
  powershell -ExecutionPolicy Bypass -File scripts\respaldar.ps1
  powershell -ExecutionPolicy Bypass -File scripts\restaurar.ps1 -Archivo "C:\ProgramData\Comedor\backups\comedor-....db"
  ```

- Compruebe logs en `C:\ProgramData\Comedor\logs` y el Visor de eventos si algo falla.
- Para quitar el servicio: `scripts\instalar-servicio.ps1 -Quitar`.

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
