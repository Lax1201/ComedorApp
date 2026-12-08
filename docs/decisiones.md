# Decisiones, supuestos y desviaciones — Fase 1

**Fecha:** 7 de diciembre de 2026
**Alcance:** mecanismo de impresión backend → AON PR-200 por USB.
**Especificación de referencia:** `docs/especificacion-tecnica.md` v1.1 (no se modificó).

Este documento registra las decisiones tomadas durante la Fase 1 para que la Fase 2 no las
redescubra ni las contradiga. También registra los supuestos que la prueba física debe
confirmar o corregir.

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

## 14. Riesgos y pendientes físicos

1. **Hardware no confirmado:** ESC/POS completo, code page, columnas, corte, modo USB/COM y
   bidireccionalidad. Dependen de `docs/calibracion-impresora.md`.
2. **Spooler y fases:** los `JOB_STATUS_*` y `PRINTER_STATUS_*` pueden variar según el driver.
   La clasificación es conservadora; el reporte físico dirá si hay que ajustar la mezcla de
   banderas.
3. **Impresora solo para un usuario:** el servicio LocalSystem no la verá. Requiere
   instalación para todo el equipo o una cuenta de servicio específica.
4. **Cola doble:** si el spooler retiene un trabajo y la impresora lo imprime tarde, el
   monitor puede declarar ERROR solo si confirma la cancelación sin que haya empezado. El
   escenario 9.6 de la guía mide exactamente ese riesgo. No hay reimpresión automática.
5. **Tiempos:** `JobTimeoutSeconds = 30` es un supuesto. Si la impresora tarda más en
   arrancar desde apagada, habrá que subirlo. Se calibra con el escenario de apagado.
6. **Bidireccional:** si `ReadPrinter` no funciona, el diseño no depende de él; el estado del
   spooler es la fuente principal.
7. **COM/WinUSB:** si la PR-200 no aparece como impresora del spooler, la Fase 2 necesitará
   un transporte adicional. No se implementó por adelantado, como pide la especificación.

---

## 15. Estado de la Fase 1

- Solución, biblioteca, consola, API y pruebas implementadas.
- Pruebas automáticas: **47/47 en verde**.
- Prueba de humo de la API con `FileTransport`: ticket generado, 202 ENVIADO y estado final
  VERIFICADO; archivos `.bin`/`.txt` verificados.
- `listar` se probó en esta laptop: enumera las impresoras instaladas con nombre, puerto,
  driver y estado.
- **Pendiente de cierre:** la ejecución de `docs/calibracion-impresora.md` con la PR-200
  física. Hasta entonces, los valores de `Printing` siguen siendo supuestos.

## 0. Fase 2 — configuración de impresión aceptada

- La configuración de impresión de la Fase 1 (incluido `StoreName: "Desayunos La Bajada"`) se aceptó como definitiva sin calibración adicional; no se modifican sus valores en la Fase 2.
