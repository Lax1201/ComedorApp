# Decisiones, supuestos y desviaciones — Fases 1 y 2

**Fecha:** 7 de diciembre de 2026
**Alcance:** sistema completo de comandas (impresión USB, backend, PWA, operación).
**Especificación de referencia:** `docs/especificacion-tecnica.md` v1.1 (no se modificó).

La sección de Fase 1 queda como registro histórico. La configuración de impresión de la Fase 1
fue aceptada como definitiva y la Fase 2 no la modificó. Las decisiones del sistema completo
están en la sección 15.

---

## 1. Alcance respetado

No se implementó base de datos, EF Core, SQLite, entidades, catálogo, comandas, numeración,
pagos, reportes, PWA, administración con PIN, HTTPS, respaldos ni cola persistente. La API
solo expone los endpoints de prueba descritos en la Fase 1. La cola es en memoria porque se
elimina en la Fase 2.

La solución se creó con el SDK 10.0.302. La solución es `ComedorApp.sln` (formato clásico);
el SDK 10 genera `.slnx` por defecto, por lo que se convirtió explícitamente y se eliminó el
`.slnx`.

---

## 2. Estructura de la biblioteca

- `Comedor.Printing` apunta a `net10.0` sin dependencias de ASP.NET. El código Windows está
  marcado con `[SupportedOSPlatform("windows")]` y se protege con `OperatingSystem.IsWindows()`.
- `WindowsSpoolerTransport` es la única clase con P/Invoke. File y Fake no tocan Windows.
- Las pruebas automáticas solo usan Fake/File y corren en cualquier sistema.
- `Comedor.PrintSpike` lee la configuración de `src/Comedor.Api/appsettings.json` (o de
  `../api/appsettings.json` en la publicación). No hay dos copias de la configuración.
  También acepta variables de entorno (`Printing__PrinterName`, etc.).

---

## 3. Code page y codificación

- La especificación propone `ibm858`. En .NET, `ibm858` **no es un nombre reconocido**;
  el proveedor `CodePagesEncodingProvider` acepta `cp858` o el número `858`. Se agregó
  `CodificacionEscPos` para resolver alias (`ibm858 → cp858/858`, y el caso general
  `ibmNNN`/`cpNNN`). El valor de configuración puede seguir siendo `ibm858`.
- `EscPosBuilder` codifica carácter por carácter con `EncoderFallback.ExceptionFallback`;
  los caracteres no representables se sustituyen por `?` y se registra una advertencia
  (una por carácter distinto), sin lanzar excepción.
- La prueba `acentos` usa una correspondencia supuesta entre `ESC t n` y codificación:
  `0=ibm437`, `2=ibm850`, `3=ibm860`, `4=ibm863`, `5=ibm865`, `16=windows-1252`,
  `17=ibm866`, `18=ibm852`, `19=ibm858`, `25=windows-1257`. La PR-200 puede usar otra
  tabla; por eso cada línea lleva su etiqueta y la persona anota la que se vea correcta.
  No se asume que la impresora soporte tildes/ñ hasta que el reporte lo confirme.

---

## 4. Corte

- El comando inicial es `1D 56 42 03` (`GS V 66 3`, supuesto). La prueba `corte` envía
  además `1D 56 01` (parcial) y `1D 56 00` (total) de forma explícita para comparar.
- `EscPosBuilder.Cortar()` usa el comando configurado y respeta `EnableCut`. El avance previo
  lo hace el renderizador (`FeedLinesBeforeCut`), no el builder, para que los bytes de corte
  sean predecibles en las pruebas.
- La prueba `corte` usa comandos crudos explícitos aunque `EnableCut` esté desactivado:
  su propósito es calibrar el hardware.

---

## 5. Endpoints de prueba y seguridad

- `Printing:EnableTestEndpoints` controla `/api/impresion/prueba`,
  `/api/impresion/prueba/{id}` y `/api/impresion/impresoras`. En la Fase 1 queda en `true`
  en `appsettings.json` porque la aceptación incluye probar la API publicada como servicio.
- **Fase 2:** estos endpoints deben apagarse por defecto en producción y protegerse con PIN
  (token de sesión corto, límite de intentos), como indica la especificación 10.5. No se
  implementó PIN ahora porque la administración está fuera del alcance de la Fase 1.
- `/api/impresion/estado` y `/api/salud` quedan siempre disponibles; son de diagnóstico.
- Solo HTTP en `0.0.0.0:5080` (desarrollo). HTTPS/certificados son de la Fase 2.
- La API usa `UseWindowsService()`; en consola es un no-op y permite `dotnet run`.
- El listado de impresoras y la prueba bidireccional usan el spooler de Windows directamente,
  aunque el transporte configurado sea File, porque son herramientas de hardware.

---

## 6. Semántica de envío y reintentos

- `WindowsSpoolerTransport` usa `StartDocPrinterW` con `pDatatype = "RAW"`, verifica que
  `WritePrinter` escriba todos los bytes y devuelve el id del trabajo.
- `TransportSubmitResult.FalloAntesDeCrearElTrabajo` es `true` solo cuando no se creó el
  trabajo (OpenPrinter/StartDocPrinter). En ese caso el monitor reintenta hasta 3 intentos
  en total, con esperas de 500 ms y 1 s.
- Cualquier fallo después de crear el trabajo (WritePrinter, EndPage, EndDoc, timeout del
  spooler) se devuelve como fallo **no reintentable**. La API responde 502 con el id si lo
  tiene y recomienda no reenviar y revisar la cola. No se inicia un seguimiento automático
  en ese caso porque el contrato de 202 presupone aceptación; la Fase 2 podrá convertirlo en
  `RESULTADO_INCIERTO` persistido.
- Una excepción inesperada del transporte se trata como fallo posterior a la creación (no se
  reintenta) para no duplicar impresiones.
- **Nunca** hay reenvío ni reimpresión automática después de que el spooler aceptó el trabajo.

---

## 7. Monitor de trabajos

`PrintJobMonitor` implementa las reglas 5.4/5.5 con estas precisiones:

- VERIFICADO:
  - trabajo observado `Impreso` o `Completo`, sin problema observado durante la impresión; o
  - desaparece de la cola sin ninguna bandera de problema observada y `GetHealthAsync`
    posterior devuelve `Ok`.
- ERROR:
  - fallo al crear el trabajo (sin aceptación); o
  - al vencer el tiempo, el trabajo existía y **nunca** se observó imprimiéndose, se intentó
    cancelar y se confirmó su desaparición. Se requirió al menos una consulta exitosa para
    no declarar ERROR basándose solo en consultas fallidas.
- RESULTADO_INCIERTO:
  - se observó una bandera de error/offline/sin papel/atasco después de que el trabajo
    empezó a imprimirse (se devuelve sin esperar al timeout);
  - desaparece después de haberse visto una bandera de problema;
  - desaparece con salud posterior anormal;
  - vence el tiempo mientras se imprime o ya empezó;
  - vence el tiempo y no se confirma la cancelación;
  - no hubo ninguna consulta exitosa.
- La cancelación se intenta al vencer el tiempo con el trabajo sin empezar. Se confirma con
  hasta 5 consultas separadas por el intervalo de sondeo (500 ms en producción); si no se
  puede confirmar, es incierto. Si durante la confirmación el trabajo aparece imprimiéndose
  o completo, no se declara ERROR.
- El intervalo de sondeo del monitor es 500 ms (constante funcional), independiente de
  `HealthPollSeconds`, que se reserva para sondeos de la API/consola.
- No se implementó todavía la recuperación al reiniciar el servidor con trabajos
  `EN_PROCESO`/`ENVIADO`, porque no hay base de datos. Es de la Fase 2.

---

## 8. WindowsSpoolerTransport

- Todas las operaciones se ejecutan en `Task.Run` y se esperan con tiempo límite:
  envío 20 s, consulta/cancelación 5 s, salud 5 s, bidireccional 10 s. Los P/Invoke en sí no
  se pueden cancelar; el límite evita bloquear el hilo HTTP, pero una llamada nativa lenta
  puede seguir en segundo plano. Por eso un timeout de envío se considera no reintentable.
- Estado del trabajo: `GetJob` nivel 1 (`JOB_STATUS_*`). Estado de la impresora:
  `GetPrinter` nivel 2 (`PRINTER_STATUS_*`). Las banderas de impresora se mezclan con las del
  trabajo solo si el trabajo no está en fase terminal (para no declarar incierto un trabajo
  ya completo porque la impresora se apagó después).
- `Atascado` se deriva de `PRINTER_STATUS_PAPER_JAM`; no hay un flag de atasco por trabajo.
- Se devuelven `RawFlags` (trabajo), `RawFlagsImpresora` y sus hexadecimales para diagnóstico.
- Si la impresora no existe o no hay permisos, `GetHealthAsync` devuelve `NoEncontrada` o
  `NoDisponible` con un mensaje claro, no una excepción.
- `ProbarBidireccionalAsync` escribe `DLE EOT 1..4` y llama `ReadPrinter` con 1.5 s por
  lectura. No se asume que funcione; el reporte físico decidirá si se usa en la Fase 2.
- La enumeración de impresoras usa `EnumPrintersW` nivel 2 y verifica el nombre, puerto,
  driver y estado.

---

## 9. FileTransport, FakeTransport y pruebas

- `FileTransport` escribe `.bin` + `.txt` en `DumpDirectory`, con nombre seguro, y simula
  escenarios: éxito, offline, sin papel, atasco, desaparece sin error, queda en cola y error
  durante la impresión. La API usa el escenario “éxito” por defecto; los escenarios se
  seleccionan instanciando el transporte en pruebas.
- `EscPosPreview` es un decodificador limitado a los comandos que genera el builder
  (ESC @, ESC a, ESC E, ESC t, ESC d/J, GS !, GS V, LF). No interpreta todo ESC/POS.
- `FakeTransport` permite programar resultados de envío, estados de trabajo, salud y
  cancelación, además de delegados. Las pruebas cubren los escenarios 5.4/5.5 y los bytes
  ESC/POS.
- Total de pruebas automáticas: 47, todas sin hardware.

---

## 10. Comandos y diferencias con la especificación 5.6

La Fase 1 pidió explícitamente estos nombres, que difieren de la especificación 5.6:

| Especificación 5.6 | Fase 1 | Motivo |
|---|---|---|
| `negrita-doble` | `formato` | El prompt de Fase 1 lo llama así. |
| `leer-estado-escpos` | `bidireccional` | El prompt de Fase 1 lo llama así. |
| — | `reimpresion` | Solicitado en Fase 1 para probar la marca. |
| `estado` (30 s) | `estado` (30 s) | Se mantiene; además muestra el último trabajo guardado en `%LOCALAPPDATA%\Comedor\PrintSpike\ultimo-trabajo.txt`. |

- El comando `listar` y el modo `estado` funcionan sin hardware especial.
- Los comandos de impresión guardan el último id de trabajo para que `estado` pueda mostrar
  su evolución. Ese archivo es una comodidad de diagnóstico, no una cola persistente.

---

## 11. API y cola en memoria

- La cola de envío es un `SemaphoreSlim(1,1)`: los envíos se serializan y no se intercalan
  trabajos. El seguimiento del monitor corre en segundo plano por trabajo; no se espera a
  que termine para responder 202.
- Se conservan las últimas 50 pruebas en memoria. Al superar ese límite se descarta la más
  antigua. Al reiniciar la API se pierden, como corresponde a la Fase 1.
- La respuesta 202 siempre informa `ENVIADO` aunque el transporte simulado complete al
  instante; el estado posterior se consulta con `GET /api/impresion/prueba/{id}`.
- Los errores se devuelven como `ProblemDetails` en español. El cuerpo JSON inválido y los
  tipos no válidos devuelven 400; los fallos de envío, 502; las pruebas inexistentes, 404.
- La validación del tipo es estricta: minúsculas y sin espacios, exactamente uno de
  `texto|acentos|ancho|formato|corte|ticket|reimpresion`.
- Los logs son estructurados y usan `ILogger`; no se registran secretos.

---

## 12. Publicación y servicio

- `scripts/publicar.ps1` publica `win-x64`, self-contained, en
  `C:\Comedor\publicado\api` y `C:\Comedor\publicado\spike`. La ruta es configurable con
  `-Destino`.
- `scripts/probar-como-servicio.ps1` registra el servicio temporal `ComedorApiPrueba`
  (LocalSystem por defecto), inicia, prueba y permite quitarlo con `-Quitar`.
- El problema clásico de las impresoras USB: si Windows la instaló solo para el usuario,
  LocalSystem no la ve. El script lo detecta (NoEncontrada/NoDisponible o error de envío) y
  explica cómo instalar la impresora para todos los usuarios o cómo usar `-Cuenta`.
- El servicio usa `UseWindowsService()` y sigue funcionando en consola.
- `appsettings.json` incluye `Urls: http://0.0.0.0:5080`. En `dotnet run`, el perfil de
  lanzamiento usa la misma URL.
- La contraseña de una cuenta alternativa se pide con `Get-Credential` si no se pasa
  `-Password`; no se guarda en el repositorio.

---

## 13. Supuestos de contenido

- El ticket de ejemplo usa datos fijos (comanda 012, cliente Peña, total `C$ 120.00`) tomados
  del ejemplo de la especificación. **No son precios reales**; es un fixture de calibración.
- `StoreName` inicial es “Nombre del comedor” y debe cambiarse por el nombre real antes de
  operar.
- La fecha/hora del ticket es la hora local de la laptop. No se agregó una librería de zonas
  horarias en la Fase 1; la laptop debe estar configurada en America/Managua.
- El nombre del establecimiento y los textos del ticket se imprimen con el code page
  configurado. Si la persona usa caracteres no representables, el builder los sustituye por
  `?` y registra advertencias (la API aún no las expone en la respuesta, solo en los dumps de
  FileTransport y en la consola del Spike).

---

## 14. Estado de la Fase 1 y configuración aceptada

- Solución, biblioteca, consola, API y pruebas implementadas.
- Pruebas de la Fase 1: **47/47 en verde**.
- `listar` se probó en la laptop de desarrollo: enumera las impresoras instaladas con nombre,
  puerto, driver y estado.
- La configuración de impresión de la Fase 1 (nombre de impresora, `Columns`, code page,
  comando de corte, avance, tiempos y `StoreName: "Desayunos La Bajada"`) se aceptó como
  **definitiva y verificada con la impresora física**, sin calibración adicional. No se
  modificó en la Fase 2.

---

## 15. Fase 2 — decisiones del sistema completo

### 15.1 Alcance y estructura

- Se implementaron los sprints 2 a 6: persistencia, PWA, órdenes/pagos, reportes y operación.
- `Comedor.Pwa` es una PWA vanilla TypeScript con Vite; no usa un framework de componentes.
- La API sirve la PWA compilada desde `wwwroot` y resuelve las rutas del cliente con fallback a
  `index.html`. Los archivos estáticos se sirven antes del middleware de administración.
- Los datos, respaldos, logs y configuración sensible viven en `C:\ProgramData\Comedor`, fuera de
  la carpeta de binarios.
- Se conservaron `Comedor.PrintSpike`, `publicar.ps1` y `probar-como-servicio.ps1` de la Fase 1
  como herramientas de diagnóstico, sin ampliarlos. La publicación de producción usa scripts
  nuevos.

### 15.2 Base de datos y fechas

- EF Core 10 + SQLite, migración `Inicial` incluida. `journal_mode=WAL`,
  `foreign_keys=ON` en cada conexión y `busy_timeout=10000` mediante un interceptor.
- Se usan TEXT UTC ISO-8601 para fechas y TEXT `yyyy-MM-dd` para la fecha operativa y
  `FechaReporte`, según la especificación.
- Los enums se guardan como texto (`PARA_AQUI`, `PAGADA`, etc.) y hay índices únicos para
  `(FechaOperativa, NumeroDiario)` y `ClaveIdempotencia`.
- La zona horaria es America/Managua; si el sistema no tiene la zona IANA se usa un UTC−6 fijo
  (no `Central Standard Time`, que aplica horario de verano en Windows). `HoraCorteOperativo`
  por defecto es `00:00`.
- El catálogo DEMO se siembra solo en Development, con nombres DEMO y precios ficticios.

### 15.3 Comandas, idempotencia y numeración

- La clave de idempotencia se toma del encabezado `Idempotency-Key`; si no está, del campo
  `claveIdempotencia`. El encabezado tiene prioridad.
- La huella se calcula con SHA-256 sobre una representación canónica (tipo, cliente,
  observaciones y líneas ordenadas). Misma clave + misma huella devuelve la comanda original
  (`200`, `reutilizada=true`); huella distinta devuelve `409`.
- La creación se serializa con un `SemaphoreSlim` estático en proceso, se re-verifica la clave
  dentro del bloqueo y se usa una transacción para insertar comanda + detalles + trabajo
  `ORIGINAL`/`PENDIENTE`.
- La numeración diaria usa el máximo + 1 dentro de la transacción. La restricción única es la
  red de seguridad; si aparece un conflicto de numeración se reintenta hasta 3 veces. Si el
  conflicto es de clave de idempotencia, se recupera la comanda existente.
- Los totales se recalculan en el servidor con precios de la base, en centavos y con aritmética
  comprobada. No se confía en precios del cliente.
- El pago es idempotente mediante un `UPDATE` condicionado a `SIN_PAGAR`; la primera operación
  registra `FechaPago` y las siguientes no la cambian.
- La reimpresión es una acción humana que crea un trabajo `REIMPRESION` con `NumeroIntento`
  máximo + 1. La reimpresión imprime la comanda completa actualizada, incluidas las adiciones.
- Las adiciones usan el mismo bloqueo en proceso y una transacción: validan que la comanda esté
  `SIN_PAGAR` y tenga `CantidadPlatos == 1`, asignan `max(NumeroRonda) + 1`, insertan nuevas
  líneas con el precio vigente, actualizan `TotalCentavos` sin tocar `CargoEmpaqueCentavos` y
  crean `AdicionComanda` + `TrabajoImpresion` `ADICION`/`PENDIENTE`. La idempotencia se guarda
  en `AdicionComanda.ClaveIdempotencia` (única) con su huella; misma clave y huella devuelve
  `200`, huella distinta `409`. No existe endpoint para editar ni cancelar líneas.
- Los clientes con crédito se guardan en `ClienteCredito` (lista cerrada administrada con PIN);
  una comanda se vincula con `ClienteCreditoId` y estado `A_CREDITO` al crearla o mediante
  `PUT /api/comandas/{id}/credito` sólo si estaba `SIN_PAGAR`. Los abonos usan
  `AbonoCredito.ClaveIdempotencia` única y se validan contra el saldo pendiente. Tras cada
  cambio de cuenta se ejecuta en la misma transacción una sincronización FIFO por
  `(FechaCreacion, NumeroDiario)`: las comandas cubiertas quedan `PAGADA` con la fecha del último
  abono que las cubrió y las demás `A_CREDITO` con `FechaPago = null`. La anulación con PIN no
  borra el abono, lo marca `Anulado` y recalcula la cuenta.
- Los gastos misceláneos (`GastoMiscelaneo`) se registran con `Concepto` y `MontoCentavos > 0`
  sin PIN, pero con `ClaveIdempotencia` única y `HuellaSolicitud` SHA-256 (concepto + monto),
  bajo el mismo `BloqueoComedor.Comandas` usado por comandas y créditos. El servidor asigna
  `FechaOperativa` y `FechaCreacion`; misma clave y huella devuelve `200`, huella distinta `409`.
  La anulación con PIN es idempotente, marca `Anulado` con fecha y motivo opcional y nunca borra
  el gasto. El reporte diario agrega `Gastos` vigentes, `TotalGastosCentavos` y
  `NetoCentavos = TotalCentavos - TotalGastosCentavos` sin alterar `TotalCentavos`.

### 15.4 Cola de impresión y recuperación

- `PrintQueueService` es un `BackgroundService` que procesa un trabajo `PENDIENTE` a la vez,
  en orden de creación, usando los transportes y el `PrintJobMonitor` de la Fase 1.
- El trabajo pasa a `EN_PROCESO` con `FechaEnvio`; al ser aceptado por el spooler pasa a
  `ENVIADO` con el `IdTransporte`; el monitor decide `VERIFICADO`, `ERROR` o
  `RESULTADO_INCIERTO`. No hay reintentos después de la aceptación.
- Si falla la creación del trabajo, se marca `ERROR`; si falla después de crearlo, se marca
  `RESULTADO_INCIERTO` para no duplicar.
- Al iniciar, los trabajos `EN_PROCESO`/`ENVIADO` se marcan `RESULTADO_INCIERTO`; se intenta
  cancelar en el spooler solo si sigue en cola limpia y sin banderas de problema.
- El procesamiento de comandas y la prueba administrativa comparten una `PrintSubmissionGate`
  para no intercalar envíos.
- Los reportes se renderizan en el momento de procesar el trabajo, por lo que incluyen las
  comandas registradas hasta ese instante.

### 15.5 API y PWA

- Endpoints públicos de catálogo, comandas, estado de impresión y reportes. La PWA usa
  `fetch` con rutas relativas; en desarrollo Vite redirige `/api`.
- Listado de comandas: 20 por página; si hay búsqueda `q`, se buscan todas las fechas; si no,
  se usa la fecha operativa actual. La búsqueda acepta número exacto o nombre parcial.
- Los endpoints de prueba de la Fase 1 quedan **apagados por defecto**
  (`Printing:EnableTestEndpoints=false`). Si se habilitan, exigen token administrativo. La
  prueba de impresión de la administración usa `PrintTestService` y tiene su propio endpoint de
  consulta bajo `/api/admin`.
- La PWA usa rutas hash (`#/...`) para no depender de reescritura del servidor; el servicio
  igualmente tiene fallback a `index.html`.
- La PWA precachea el shell y trata `/api` como **NetworkOnly**: no se crean comandas sin
  conexión. Los indicadores de servidor/impresora se consultan periódicamente.
- La clave de idempotencia se genera al entrar a la revisión, se guarda con el borrador en
  `localStorage` y se reutiliza en reintentos. El borrador se borra tras el éxito.
- El estado de impresión se muestra con matices: `ENVIADO` nunca se presenta como impreso.
- El token administrativo se guarda en `sessionStorage` y se envía en `X-Comedor-Token`; al
  expirar o recibir 401, la PWA lo descarta y pide el PIN.

### 15.6 Administración con PIN

- El PIN se guarda con PBKDF2-SHA256, 100 000 iteraciones, sal aleatoria de 16 bytes y hash de
  32 bytes; la comparación es de tiempo constante.
- La sesión dura 30 minutos, es un token aleatorio de 32 bytes en memoria y se valida en el
  middleware. Tras 5 intentos fallidos por IP, se bloquea 5 minutos.
- El PIN inicial se toma de `Admin:PinInicial`, que en producción se escribe en
  `C:\ProgramData\Comedor\config\admin.json` por el script de instalación. Solo se usa si la
  base aún no tiene PIN; no se sobrescribe un PIN existente.
- **No se implementó cambio de PIN** en esta versión. Es una mejora futura; el PIN inicial debe
  conservarse. Para un reinicio desde cero se puede restaurar/eliminar la base, lo que no es una
  operación normal.
- El middleware protege `/api/admin/*` (excepto login) y, cuando están habilitados, los
  endpoints de prueba de impresión de la Fase 1.
- El endpoint de login no requiere token, pero está limitado por intentos. El logout revoca el
  token.
- La administración incluye CRUD de categorías, productos y plantillas, estado del servidor,
  prueba de impresión y respaldo inmediato. Los productos no se eliminan; se desactivan.

### 15.7 HTTPS, servicio y firewall

- Los scripts nuevos son `publicar-produccion.ps1`, `nuevo-certificado-local.ps1`,
  `instalar-servicio.ps1`, `respaldar.ps1`, `restaurar.ps1` y `verificar-todo.ps1`.
- `nuevo-certificado-local.ps1` crea una CA local y un certificado de servidor con SAN para el
  nombre, la IP, `localhost` y `127.0.0.1`, exporta la CA `.cer`/`.pem` y el PFX, instala la CA
  en el almacén Raíz de Windows (si se ejecuta como administrador) y escribe
  `C:\ProgramData\Comedor\config\https.json`.
- La API carga archivos JSON de `Comedor:ConfigDirectory` en producción (no en Testing). La
  sección `Https` configura Kestrel: HTTPS en `0.0.0.0:5081` y HTTP local en `localhost:5080`.
  Los archivos `https.json` y `admin.json` se restringen a Administradores/SYSTEM.
- El servicio definitivo se llama `ComedorApi`, corre como `LocalSystem` por defecto, arranca
  automáticamente y tiene acciones de recuperación. La regla de firewall abre solo el puerto
  HTTPS desde `LocalSubnet`; el HTTP local no se expone.
- La API fija su content root en su carpeta publicada para que el servicio lea appsettings y la
  PWA correctamente aunque arranque desde System32.
- La autenticación es por PIN; no hay CORS porque la PWA se sirve desde el mismo origen. En
  desarrollo se usa el proxy de Vite.

### 15.8 Respaldos y logs

- `BackupService` usa `SqliteConnection.BackupDatabase` (API consistente de SQLite), verifica
  `PRAGMA integrity_check` y aplica retención (14 por defecto). Si se configura, copia el
  respaldo a otra ubicación.
- El respaldo automático corre a las 00:30 local; si `EjecutarAlIniciar` está activo y no hay
  respaldo del día, se crea uno al arrancar para no quedar sin copia tras una instalación.
- `scripts\respaldar.ps1` usa el endpoint administrativo; `scripts\restaurar.ps1` detiene el
  servicio, guarda una copia de seguridad de la base actual, reemplaza la base y reinicia.
- Serilog escribe logs estructurados en `C:\ProgramData\Comedor\logs` con rotación diaria y
  retención de 14 archivos. Los errores de impresión quedan además en `MensajeError`.

### 15.9 Pruebas y verificación

- Pruebas .NET: **109** (56 de impresión + 53 de API). Pruebas PWA: **59**.
- Cubren: bytes ESC/POS, tickets, monitor, idempotencia concurrente, numeración, totales,
  precios históricos, recuperación al reiniciar, cola con `FakeTransport`, pago idempotente,
  reimpresión, reportes, respaldo consistente, administración con PIN, opciones de preparación
  obligatorias (rechazo sin opción/opción inválida, persistencia y cancelación atómica del plato
  rápido en la PWA), cargo automático de empaque para llevar (total, ticket, reporte y UI),
  cantidad de platos iguales, copia de pedidos para otro cliente, adiciones por rondas
  (idempotencia, rechazo de comandas pagadas o de varios platos, ticket exclusivo y reporte) y
  créditos (CRUD con PIN, comandas a crédito, abonos idempotentes, FIFO, anulación con PIN,
  comprobante manual y totales de reporte), gastos misceláneos (registro con idempotencia y
  validaciones, conceptos recientes limitados a 8, anulación idempotente con PIN, totales del
  día, reporte con neto y ticket con sección condicional), reorganización de catálogo e imágenes
  (fixture real migrado sin perder 209 comandas/860 líneas/total C$ 16,910.00, categorías y
  orden global, Empaque inactivo, subida/reemplazo/eliminación de imágenes, validación de tipo,
  tamaño y bytes mágicos, ruta pública con caché inmutable) y diseño de pedidos (cuadrícula de
  tarjetas, filtros por categoría y Rápidos, placeholders y pruebas de actualización de UI).
- Prueba de humo manual: API publicada, PWA servida, login administrativo, respaldo y prueba de
  impresión; HTTPS con certificado generado y SAN verificada.
- Pendiente de verificación **física/Android** (no se puede automatizar aquí): instalación de la
  CA en el Android real, instalación de la PWA, impresión desde el teléfono, escenarios de error
  con el sistema completo, reinicio con trabajos pendientes, restauración real y un día de
  operación. La lista está en `docs/manual-operativo.md`.

### 15.10 Desviaciones y supuestos menores

- Se agregaron endpoints de diagnóstico/administración no listados textualmente en la spec:
  `GET /api/admin/estado`, `POST /api/admin/respaldo`, `POST /api/admin/logout`,
  `GET /api/admin/impresion/prueba/{id}` y `GET /api/admin/categorias|productos|plantillas`
  (la spec pide CRUD bajo `/api/admin/*`; los nombres concretos son una decisión de
  implementación).
- El reporte agrupa por producto **y precio unitario histórico**; si el precio cambió en el día
  pueden aparecer dos líneas. Es la forma de no falsear subtotales históricos.
- El reporte y los indicadores de ventas incluyen **todas las comandas de la fecha**, pagadas o
  no. El estado de pago se consulta por separado en Órdenes; no se filtra el reporte por pago.
- Por decisión operativa, la pantalla de "Nuevo pedido" de la PWA no captura observaciones
  generales ni texto libre por línea; la solicitud envía `observacionesGenerales` vacío. Las
  líneas usan `Observaciones` para guardar la opción de preparación obligatoria del producto.
  El backend conserva ambos campos y la API sigue aceptándolos para otros clientes o
  integraciones futuras.
- Las opciones de preparación se guardan como JSON en `Productos.OpcionesPreparacionJson`
  (máximo 1000 caracteres) y se editan en Administración separadas por coma. El backend
  normaliza y valida (máximo 12 opciones, 40 caracteres cada una) y rechaza con HTTP 400 una
  comanda que omita la preparación o envíe una opción no configurada. La PWA resuelve las
  opciones de los platos rápidos desde el catálogo; si se cancela una selección, no agrega
  ninguno de sus componentes.
- Los pedidos PARA_LLEVAR suman automáticamente C$ 5.00 (500 centavos) de empaque en el servidor
  (el cliente nunca envía el total); `Comanda.CargoEmpaqueCentavos` tiene valor por defecto `0`
  para órdenes históricas. El cargo se expone en la API, se imprime antes del total en el ticket
  de cocina, se muestra en el detalle y se agrega al reporte diario como la línea agrupada
  "Empaque para llevar" (cantidad de comandas con cargo, precio unitario y subtotal).
- `Comanda.CantidadPlatos` (default `1`, máximo `50`) multiplica las cantidades reales de
  `DetalleComanda`, el empaque y el total; se incluye en la huella de idempotencia. El ticket de
  cocina muestra el banner `*** N PLATOS IGUALES ***`, la cantidad por plato y el empaque total.
  La PWA permite repetir el pedido para otro cliente o copiarlo desde el detalle usando el
  catálogo activo, con nombre vacío y una clave de idempotencia nueva.
- Las adiciones por rondas solo se permiten en comandas `SIN_PAGAR` de un plato; la PWA oculta
  el botón en los demás casos y el backend rechaza con `409`. El modo adición reutiliza el
  catálogo, platos rápidos y modal de preparación existentes, mantiene borrador/clave propios
  en `localStorage`, no muestra control de platos y no suma empaque. El ticket de adición
  imprime únicamente los ítems de la ronda nueva con subtotal agregado, nuevo total acumulado y
  marca `ADICIÓN A COCINA`.
- El módulo de créditos agrega `ClienteCredito`, `AbonoCredito` y `Comanda.ClienteCreditoId`,
  además de `A_CREDITO` en `EstadoPago` y `COMPROBANTE_CREDITO` en `TipoImpresion`. La PWA ofrece
  **Créditos** en Inicio, **Pasar a crédito** en el detalle de una comanda `SIN_PAGAR`, filtro y
  badge azul `CRÉDITO` en Órdenes, y administración de clientes con PIN en Administración; la
  anulación de abonos pide PIN y el comprobante sólo se encola manualmente. **Nuevo pedido ya no
  muestra la opción "Cargar a crédito"**: el nombre del cliente es siempre texto libre, el
  borrador no guarda `clienteCreditoId` (los borradores antiguos con esa propiedad extra se
  ignoran) y `cuerpoCrearComanda` no envía `clienteCreditoId`; el backend conserva
  `clienteCreditoId` opcional para clientes externos y la asignación de crédito sigue disponible
  desde Órdenes. El reporte diario expone `TotalCreditoGeneradoCentavos` y
  `TotalAbonosCreditoCentavos`.
- El módulo de gastos misceláneos agrega `GastoMiscelaneo` y la migración `GastosMiscelaneos`.
  La PWA ofrece **GASTOS** en Inicio (`#/gastos`) con captura rápida sin PIN, chips de hasta 8
  conceptos recientes, selector de fecha, total del día y anulación con PIN; reutiliza la clave
  de idempotencia si falla la red. Ventas del día muestra **Gastos del día** y **Neto (Ventas -
  Gastos)** y lista los gastos vigentes debajo de los productos. El ticket de reporte solo agrega
  `GASTOS DEL DÍA`, `TOTAL GASTOS` y `NETO (VENTAS - GASTOS)` cuando hay gastos vigentes; sin
  gastos conserva el formato y los bytes anteriores. La anulación administrativa acepta cuerpo
  vacío o `{ motivo }` y es idempotente.
- La vista previa de tickets (`/api/impresion/comanda/{id}/vista-previa` y
  `/api/impresion/reporte/{fecha}/vista-previa`) reutiliza el mismo `TicketRenderer` y modelo que
  la impresión real, pero devuelve el texto decodificado sin tocar el transporte ni la cola. La
  PWA la muestra en un modal desde el resultado del pedido, el detalle de la comanda y Ventas.
- La prueba de impresión administrativa no crea un `TrabajoImpresion` persistente; usa el
  servicio de pruebas de la Fase 1 y vive en memoria. La cola de comandas/reportes sí es
  persistente.
- El catálogo se reorganizó con la migración `CategoriasSimplesImagenProducto`: agrega
  `Productos.ImagenArchivo` (TEXT, máx. 200) y crea las categorías simples **Comidas (1), Cafés
  (2), Lácteos (3), Extras (4) y Bebidas (5)**. Los productos que estaban en **Desayunos** se
  reasignaron por nombre exacto; las sentencias `UPDATE` son idempotentes y toleran productos ya
  movidos o renombrados. **Empaque** se movió a Extras con `Activo = 0` y `Orden = 999` para no
  borrar historial; **Desayunos** se elimina si queda vacío o se desactiva si aún tiene
  productos. Los productos activos reciben `Orden` global por popularidad en pasos de 10
  (Gallopinto primero), y `GET /api/productos` ordena primario por `Producto.Orden`, luego por
  `Categoria.Orden` y nombre, manteniendo el filtro `categoriaId`. El formulario de producto
  nuevo en Administración usa `Orden = 999` por defecto.
- Las imágenes de producto se guardan fuera de SQLite en
  `C:\ProgramData\Comedor\media\productos` (`RutasComedor.DirectorioImagenesProductos`), con
  nombre `GUID + extensión detectada`. `POST /api/admin/productos/{id}/imagen` recibe binario
  crudo (no multipart), exige PIN, acepta JPG/PNG/WebP, valida bytes mágicos y máximo 2 MB
  leyendo con límite, guarda el archivo, actualiza `ImagenArchivo` y borra el anterior
  best-effort. `DELETE /api/admin/productos/{id}/imagen` limpia el campo y borra el archivo;
  `PUT/POST` de producto no tocan `ImagenArchivo`. La ruta anónima
  `GET /media/productos/{archivo}` valida `^[a-f0-9]{32}\.(jpg|jpeg|png|webp)$`, evita path
  traversal, devuelve el `Content-Type` correcto y `Cache-Control: public, max-age=604800,
  immutable`. `ProductoDto.ImagenUrl` expone `/media/productos/{archivo}`. La PWA muestra
  miniatura/placeholder, permite subir o reemplazar la imagen al guardar el producto (primero
  guarda y luego sube) y quitarla desde el formulario con aviso por toast; Vite proxyfica `/media` y
  el Service Worker usa `CacheFirst` (`comedor-media`, ~200 entradas / 30 días) mientras `/api/`
  sigue `NetworkOnly`.
- La pestaña **Productos** de Administración se rediseñó como una tabla editable compacta y
  semántica (`table` con `colgroup`, `min-width: 1100px` y wrapper con scroll horizontal) con
  buscador en memoria por nombre (insensible a mayúsculas y acentos) y contador visibles/total.
  Cada fila (`tr[data-producto-id]`) edita inline nombre, categoría, unidad, precio, opciones,
  orden y activo, con miniatura/placeholder, botones **Cambiar/Subir** y **Quitar** para la
  imagen, y **Guardar** con estado ocupado; las filas inactivas se atenúan sin deshabilitarse.
  La franja **Nuevo producto** solo pide nombre, categoría, precio, unidad e imagen opcional y
  crea con `Activo = true`, `Orden = 999` y sin opciones. `main.ts` marca `body.ruta-admin` para
  ampliar el contenedor a `min(100%, 1400px)` solo en Administración; las demás pestañas y sus
  clases `.fila-admin`/`.fila-campos` se conservan sin cambios.
- En Android, la PWA usa `orientation: any` en el manifest: sigue la orientación del sensor
  (vertical u horizontal) en lugar de quedar bloqueada en horizontal. El diseño principal es
  horizontal y el fallback vertical se mantiene. `main.ts` marca `body.ruta-pedido` en la ruta
  de pedidos; en landscape la cabecera
  es compacta de una fila, los filtros (Todos, categorías reales y Rápidos) quedan en una fila
  horizontal y los productos/platos rápidos se muestran en `.cuadricula-productos` con tarjetas
  `.producto-tarjeta` (imagen o placeholder de iniciales, nombre máx. 2 líneas, preparación,
  badge de cantidad y resaltado en orden). Las tarjetas de producto priorizan foto + nombre y
  no muestran precio; el precio, subtotales y total siguen en el panel de la orden, el detalle y
  los tickets. La cuadrícula usa `grid-auto-rows: max-content` y, en landscape,
  `flex: 1 1 0`, `min-height: 0`, `overflow-y: auto` y `overscroll-behavior: contain`; el
  `pedido-grid` usa `grid-template-rows: minmax(0, 1fr)` para que el catálogo y el carrito
  tengan scroll interno real. La imagen se posiciona de forma absoluta dentro de un contenedor
  4:3 con `flex: 0 0 auto` y el cuerpo de la tarjeta también es `flex: 0 0 auto`, sin recortar
  el nombre. El panel de orden queda a la derecha con `clamp(230px, 30vw, 300px)` y scroll
  interno; en teléfonos landscape (`max-height: 560px`) el pie apila resumen/empaque y botón
  Confirmar para evitar solapamientos con totales largos. En portrait (teléfono,
  `@media (orientation: portrait) and (max-width: 819.98px)`) se oculta la barra superior
  global y el botón atrás/título de la cabecera, el panel fijo de orden usa `top: 0`, y los
  controles se apilan como nombre del cliente primero y selector **Comer aquí / Para llevar**
  compacto (40px) lado a lado después; el banner de borrador queda al final y el modo adición
  muestra primero su destino compacto. El fallback vertical conserva el panel superior de 40svh.
  Todo lo anterior está acotado a `body.ruta-pedido` en portrait y no altera landscape.
  Se mantienen sin cambios borradores, idempotencia, polling, platos iguales, empaque, crédito
  y adiciones.
- El fixture de pruebas `tests/Comedor.Api.Tests/Fixtures/comedor-20261220.db` se generó a
  partir del backup real de solo lectura con datos anonimizados (112 nombres de cliente
  convertidos a `Cliente 001`…, cliente de crédito `Cliente crédito 1`, notas/motivos genéricos,
  conceptos de gasto `Gasto de prueba`, observaciones generales vacías y sin fila de
  `ConfiguracionAdministracion`). Conserva las 209 comandas, 860 líneas, total C$ 16,910.00,
  catálogo, plantillas, créditos y gastos, y el historial de migraciones previo a
  `CategoriasSimplesImagenProducto`. El backup crudo nunca se copia al repositorio;
  `scripts/preparar-datos-dev.ps1` copia el fixture (o un backup indicado con `-Archivo`) a la
  base de desarrollo, respalda la anterior como `.bak-<fecha>` y limpia `-wal`/`-shm`. La base de
  datos y las imágenes **no viajan por git**: al desplegar se aplican las migraciones sobre la
  base real respaldada previamente, y `C:\ProgramData\Comedor\media` se respalda aparte de
  SQLite. Flujo de actualización desde el repo en el servidor: `git pull --ff-only origin main`
  y luego `scripts\publicar-y-reiniciar.ps1` como administrador; este respalda la BD, publica en
  `C:\Comedor\publicado`, reinicia `ComedorApi` y verifica `/api/salud` sin tocar
  `C:\ProgramData\Comedor\config` ni `certs` (no se reinstalan certificados Android). Si el
  servidor no tiene herramientas de compilación, se publica en desarrollo y se copia solo
  `C:\Comedor\publicado`. `scripts\restaurar.ps1 -Archivo ...\Fixtures\comedor-20261220.db
  -Force` permite reemplazar intencionalmente la BD por el fixture completo (con respaldo
  automático `antes-restaurar-<fecha>`).
- `Productos.Orden` es una prioridad manual de visualización, no una popularidad calculada por
  ventas: menor número aparece primero; `GET /api/productos` ordena por `Producto.Orden`, luego
  `Categoria.Orden` y nombre. La migración asignó pasos de 10 (10…370) para insertar productos
  intermedios; los productos nuevos usan 999 por defecto y `Empaque` quedó inactivo con 999. Se
  edita en Administración → Productos → Orden y no afecta precios, ventas, tickets ni reportes.
- El listado de comandas usa 20 por página, sin parámetro de tamaño (suficiente para el
  comedor). Se puede hacer configurable en el futuro.
- El `HoraCorteOperativo` por defecto es 00:00; se implementó el cálculo para cualquier hora.
- La PWA no permite crear comandas offline; muestra el indicador sin conexión y exige red, como
  pide la especificación.
- La configuración de impresión no se recalibró ni se volvió a probar acentos/ancho/corte en
  esta fase; la persona confirmó que la configuración de la Fase 1 funciona con la PR-200.

### 15.11 Riesgos conocidos

1. **Verificación física/Android pendiente:** todo lo que depende del teléfono real, la red del
   negocio, el certificado instalado en Android, la impresora y un día completo de operación.
2. **Impresora instalada solo para un usuario:** el servicio LocalSystem no la verá; debe
   instalarse para todos o usar una cuenta de servicio.
3. **Doble cola:** si el spooler retiene trabajos y la impresora los imprime tarde, el monitor
   es conservador y no reenvía solo. Revisar tickets físicos antes de reimprimir.
4. **Renovación/cambio de IP:** el certificado incluye nombre e IP; si cambia la IP hay que
   regenerarlo/reinstalar la CA en Android. Se recomienda reserva DHCP y DNS del router.
5. **PIN inicial:** no hay cambio de PIN en esta versión. Proteger el PIN y los archivos de
   configuración.
6. **Monoproceso:** la API está pensada para una sola laptop y un solo proceso; SQLite y la cola
   no son de alta disponibilidad. No ejecutar dos instancias sobre la misma base.
7. **Reporte en el tiempo:** el reporte se calcula al procesar la impresión, por lo que incluye
   comandas registradas entre la solicitud y el momento de imprimir.
8. **Pruebas administrativas en memoria:** se pierden al reiniciar; no son parte de la
   contabilidad ni de la cola persistente.
9. **Dependencias de desarrollo:** los avisos de npm audit corresponden a herramientas de
   compilación; la PWA compilada no tiene dependencias de ejecución externas.

