# Prompt para agente de desarrollo — Sistema de comandas del comedor

**Versión de la especificación:** 1.1 (basada en la v1.0 del 30-nov-2026, adaptada a impresora **AON PR-200 por USB**)
**Moneda:** Córdoba nicaragüense (NIO) · **Zona horaria operativa:** America/Managua (UTC−6, sin horario de verano)

> Guarda este documento completo en `docs/especificacion-tecnica.md` del repositorio. Es la fuente de verdad del proyecto.

---

# 0. Reglas de trabajo para el agente

Eres el desarrollador principal de este sistema. Trabaja así:

1. **Avanza por sprints** (sección 15). No empieces un sprint sin haber cumplido el criterio de finalización del anterior. Al terminar cada sprint, entrega el informe descrito en la sección 17.
2. **No inventes hechos del hardware.** Del modelo AON PR-200 solo está confirmado: papel térmico de 80 mm, interfaz USB (mini-USB, dispositivo), fuente ANK de 12×24 puntos. **No está confirmado**: ESC/POS completo, code page para tildes/ñ, columnas por línea, comando de corte, ni si Windows lo expone como impresora USB o como puerto COM. Todo eso debe ser **configurable** y se calibra con una prueba física (sección 5.6). Tú no tienes acceso a la impresora: construye herramientas de prueba para que la persona las ejecute y reporte resultados.
3. **No dependas de la impresora real para avanzar.** Implementa un transporte falso (`Fake`/`File`) para desarrollo y pruebas automáticas. Los sprints 2–5 se pueden completar sin hardware.
4. **Respeta el alcance.** Lo excluido (sección 3.2) no se implementa. Las decisiones de la sección 16 no se cambian sin autorización explícita. Si algo es ambiguo o contradictorio, pregunta antes de improvisar; si es un detalle menor, elige la opción más simple y regístrala en el informe.
5. **Calidad mínima:** pruebas automáticas para la lógica crítica (numeración, idempotencia, totales, estados de impresión, generación ESC/POS), código en C# 14 / TypeScript estricto, commits pequeños con mensajes claros, sin secretos en el repositorio.
6. **Idioma:** interfaz y mensajes al usuario en español (Nicaragua). Nombres de entidades y campos como en este documento. Comentarios y documentación en español.
7. Verifica que el SDK de .NET 10 y Node.js (LTS) estén instalados antes de empezar. Si algo falta, indícalo y detente en lugar de cambiar de tecnología.

---

# 1. Objetivo del proyecto

Desarrollar una aplicación web progresiva (PWA) optimizada para Android que digitalice el registro de pedidos de un comedor, envíe comandas automáticamente a cocina mediante una **impresora térmica AON PR-200 conectada por USB a la laptop servidor**, y mantenga un registro centralizado de órdenes y ventas.

Problemas a resolver:

1. Registro manual de pedidos con papel y lápiz.
2. Comunicación de pedidos a cocina e impresión de comandas.
3. Falta de información digital sobre órdenes, productos vendidos, totales y estado de pago.

El sistema debe ser pequeño, rápido, confiable y fácil de usar. La arquitectura debe permitir agregar funcionalidades futuras sin reconstruirlo.

## 1.1. Principios de diseño

- Priorizar la simplicidad operativa; no construir lo que no resuelve un problema actual.
- Interfaz optimizada para pantallas táctiles.
- **Registrar cada orden antes de intentar imprimirla.**
- Evitar duplicaciones de órdenes **y de impresiones** (riesgo ampliado por la doble cola, ver 5.5).
- Separar el estado de la comanda del estado de impresión.
- Historial de ventas confiable.
- Sin dependencia de internet ni de servicios externos para la operación diaria.
- Tecnologías mantenibles y conocidas.

---

# 2. Cambios de la v1.1 respecto a la v1.0 (léelos primero)

## 2.1. Cambios por la impresora AON PR-200 por USB

| Tema | v1.0 | v1.1 |
|---|---|---|
| Impresora | 3nStar RPT008 | **AON PR-200** |
| Conexión | Ethernet (TCP/IP) | **USB directo a la laptop** |
| Envío de datos | Socket TCP crudo | **Spooler de Windows con datatype RAW** (`winspool.drv`), tras una capa de transporte intercambiable |
| Verificación | Consultas de estado ESC/POS bidireccionales | **Estado del trabajo y de la impresora vía spooler**; ESC/POS en tiempo real solo si la prueba física demuestra que funciona |
| Red local | Impresora con IP reservada | La impresora **ya no está en la red**: solo Android ↔ laptop por Wi-Fi |
| Instalación | Impresora y laptop pueden estar separadas | **La laptop debe quedar a ≤ 3 m de la impresora** (USB, máx. ~5 m) |
| Papel | no especificado | Rollo de 80 mm (ancho de impresión y columnas a calibrar) |

## 2.2. Ajustes menores para cerrar vacíos de la v1.0

Estos puntos faltaban o eran inconsistentes en la v1.0; impleméntalos así:

- `Comanda.ObservacionesGenerales` (TEXT, nullable): la spec pedía observaciones generales pero solo existían por línea.
- `Comanda.FechaPago` (TEXT UTC, nullable): la spec pide registrar fecha y hora del pago y no había dónde.
- `Comanda.HuellaSolicitud` (TEXT): hash del contenido de la solicitud, para detectar reutilización de una clave de idempotencia con datos distintos (responder 409).
- `TrabajoImpresion.ComandaId` pasa a ser **nullable** y `TipoImpresion` admite `REPORTE_DIARIO`; se añade `TrabajoImpresion.FechaReporte` (TEXT, nullable) y `TrabajoImpresion.IdTransporte` (TEXT, nullable: id del trabajo en el spooler).
- Endpoint `GET /api/salud` (liviano) para el indicador de conexión de la PWA.
- Endpoints de administración definidos en la sección 10.5.
- Configuración `HoraCorteOperativo` (por defecto `00:00`): hora a la que cambia la fecha operativa.

---

# 3. Alcance funcional

## 3.1. Incluido

**Órdenes:** pedidos para aquí y para llevar; nombre del cliente obligatorio; productos individuales; filtro por categorías; platos rápidos preconfigurados; modificar cantidades antes de confirmar; observaciones generales e individuales; subtotales y total automáticos; numeración consecutiva diaria; persistencia permanente.

**Impresión:** envío automático de la comanda a cocina por la PR-200 (USB); imprimir productos, cantidades, nombre, tipo de pedido y observaciones; total general discreto al final; supervisión del estado; reimpresiones identificadas.

**Consulta de órdenes:** listar, buscar por número o nombre, ver detalle, total, estado de impresión y estado de pago.

**Pagos:** estado inicial SIN_PAGAR; marcar PAGADA; consultar pagadas y sin pagar.

**Reportes:** resumen diario (órdenes, productos, cantidades, precio unitario, subtotal, total general); impresión manual del reporte.

**Créditos y abonos (extensión aprobada):** clientes autorizados administrados con PIN, comandas a crédito, abonos parciales o liquidación total, sincronización FIFO de estados, anulación con PIN y comprobante manual opcional (ver 6.7, 8.4 y 9.5).

**Gastos misceláneos diarios (extensión aprobada):** registro rápido sin PIN de concepto y monto, consulta por fecha, total de gastos vigentes, anulación con PIN y motivo opcional sin borrado físico; el reporte diario desglosa gastos y neto (ver 6.8, 8.6, 9.6 y 10.2).

## 3.2. Excluido (no implementar en la v1.x sin revisión explícita)

Inventario; productos lácteos; cancelación de órdenes; modificación de órdenes confirmadas; pedidos programados; mesas; división de cuentas; facturación fiscal; contabilidad; múltiples sucursales; múltiples dispositivos de registro; app independiente de cocina; app nativa Android; ROM personalizada. Los módulos de créditos/abonos y gastos misceláneos ya fueron incorporados como extensiones aprobadas.

---

# 4. Arquitectura y tecnologías

| Componente | Tecnología |
|---|---|
| Interfaz | PWA |
| Frontend | TypeScript estricto + HTML + CSS, **Vite**, sin framework de componentes grande (vanilla con router y store mínimos; se permiten librerías pequeñas y justificadas) |
| Backend | ASP.NET Core 10, C# 14 |
| Persistencia | Entity Framework Core 10 + **SQLite** |
| Impresión | ESC/POS generado por el backend → **spooler de Windows (RAW)** → AON PR-200 por USB |
| Cliente | Android (Chrome), un único dispositivo de registro |
| Servidor | Laptop Windows |

Flujo:

```
Android (PWA) → Wi-Fi → Router local → API ASP.NET Core (laptop)
                                          ↓
                                       SQLite
                                          ↓
                          Cola persistente de impresión (propia)
                                          ↓
                        IPrinterTransport (WindowsSpooler)
                                          ↓
                              Spooler de Windows (RAW)
                                          ↓
                           USB → AON PR-200 (cocina)
```

La API es responsable de: validar órdenes, calcular totales, asignar números, guardar registros, gestionar el pago, generar reportes y administrar los trabajos de impresión. **El navegador nunca es la fuente definitiva de datos.**

## 4.1. Red local

- Router dedicado, sin dependencia de internet.
- Android por Wi-Fi; laptop por Ethernet o Wi-Fi; IP de la laptop reservada por DHCP.
- La PWA se sirve por **HTTPS** con certificado confiable para Android (requisito para instalar la PWA y usar APIs de contexto seguro como `crypto.randomUUID`).
- Resolución de nombre: no asumas que `.local` (mDNS) funciona en Android. Diseña para que funcione con **nombre definido en el DNS del router o con la IP reservada incluida en el SAN del certificado**. Se valida en el Sprint 6.

## 4.2. Operación del servidor

- La API inicia sola al encender la laptop: **servicio de Windows** (`UseWindowsService()`).
- Datos en `C:\ProgramData\Comedor\` (base de datos, copias, certificados, logs, volcados de impresión de depuración). No dentro de la carpeta de binarios.
- El servicio debe poder acceder a la impresora instalada **para todo el equipo** (no como conexión por usuario). Documenta bajo qué cuenta corre y cómo verificarlo.
- Tras un reinicio no se pierden órdenes ni trabajos pendientes.

---

# 5. Impresión por USB con la AON PR-200 (sección crítica)

## 5.1. Principio

Toda la lógica de impresión se separa en tres capas, para poder cambiar el transporte sin tocar el resto:

1. **Constructor de tickets** (`EscPosBuilder` + `TicketRenderer`): produce `byte[]` ESC/POS puros a partir de una comanda o reporte. Sin dependencias de Windows. Probado con pruebas de bytes esperados.
2. **Cola de impresión persistente** (`PrintQueueService`, `BackgroundService`): lee `TrabajoImpresion` de SQLite, procesa **uno a la vez**, actualiza estados.
3. **Transporte** (`IPrinterTransport`): entrega bytes a la impresora y consulta estado.

```csharp
public interface IPrinterTransport
{
    Task<TransportSubmitResult> SubmitAsync(byte[] data, string docName, CancellationToken ct);
    Task<TransportJobStatus> GetJobStatusAsync(string transportJobId, CancellationToken ct);
    Task<bool> TryCancelJobAsync(string transportJobId, CancellationToken ct);
    Task<PrinterHealth> GetHealthAsync(CancellationToken ct);
}
```

Implementaciones:

- `WindowsSpoolerTransport` (producción, `[SupportedOSPlatform("windows")]`).
- `FileTransport` (desarrollo): escribe `.bin` crudo y un `.txt` con vista previa en texto en `C:\ProgramData\Comedor\print-dumps\` (o ruta configurable). Simula estados configurables (éxito, error, atasco, offline) para probar la cola.
- `FakeTransport` (pruebas automáticas): en memoria, con escenarios programables.
- Opcional, solo si la prueba física lo exige: `SerialTransport` (si la PR-200 aparece como puerto COM) o `UsbRawTransport` (WinUSB). No los implementes por adelantado.

## 5.2. WindowsSpoolerTransport

- P/Invoke a `winspool.drv`: `OpenPrinterW`, `StartDocPrinterW` (con `DOC_INFO_1.pDatatype = "RAW"`; **devuelve el id del trabajo**, guárdalo en `TrabajoImpresion.IdTransporte`), `StartPagePrinter`, `WritePrinter` (verificar `written == data.Length`), `EndPagePrinter`, `EndDocPrinter`, `ClosePrinter`. Libera handles siempre (`try/finally`).
- Consulta de estado: `GetJob`/`EnumJobs` (flags `JOB_STATUS_*`: spooling, printing, printed, complete, error, offline, paperout, user_intervention, deleted, blocked) y `GetPrinter` nivel 2 (`PRINTER_STATUS_*`: paper out, offline, door open, error, paper jam, not available).
- Nombre de la impresora, columnas, code page, etc., **desde configuración**, nunca codificados.
- Todas las llamadas con tiempo límite; ninguna bloquea el hilo de solicitudes HTTP.
- Si la impresora no está instalada o el nombre no existe, `GetHealthAsync` lo reporta con un mensaje claro (no excepciones al usuario).

## 5.3. Configuración (`appsettings.json`, sección `Printing`)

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
  "DumpDirectory": "C:\\ProgramData\\Comedor\\print-dumps"
}
```

Los valores de `Columns`, `CodePage` y `CutCommandHex` son **supuestos iniciales** que la prueba física (5.6) confirma o corrige. Registra `CodePagesEncodingProvider.Instance` al iniciar para poder usar `ibm858`/`cp850`.

## 5.4. Estados de impresión (redefinidos para USB/spooler)

Estados: `PENDIENTE`, `EN_PROCESO`, `ENVIADO`, `VERIFICADO`, `ERROR`, `RESULTADO_INCIERTO`.

Reglas:

- `PENDIENTE` → creado junto con la comanda (misma transacción).
- `EN_PROCESO` → la cola tomó el trabajo y está llamando al transporte. Se guarda `FechaEnvio`.
- `ENVIADO` → el spooler **aceptó** los bytes (`WritePrinter` correcto, id de trabajo obtenido). **No significa impreso**; la UI nunca muestra "impreso" en este estado.
- `VERIFICADO` → durante la ventana de seguimiento (`JobTimeoutSeconds`) el trabajo se observó completado, **o** desapareció de la cola del spooler sin haberse observado ningún flag de error y el estado de la impresora posterior es normal. Significa "entregado a la impresora sin errores detectables", **no** "el papel llegó a cocina". Debe mostrarse con ese matiz en la UI de órdenes (p. ej. "Impresa" con ícono neutro y opción siempre disponible de reimprimir).
- `ERROR` → se tiene **certeza** de que no se imprimió: no se pudo abrir la impresora/crear el trabajo, o el trabajo sigue **sin haber empezado a imprimirse** en el spooler al vencer el tiempo y se canceló con confirmación. Guarda `MensajeError`.
- `RESULTADO_INCIERTO` → hay duda: el trabajo empezó a imprimirse y apareció un error/offline/sin papel/atasco; o venció el tiempo y no se pudo confirmar la cancelación; o el servidor se reinició con el trabajo en `EN_PROCESO`/`ENVIADO`. **Requiere intervención humana.**

Al **iniciar el servidor**, todo trabajo en `EN_PROCESO` o `ENVIADO` sin resultado final pasa a `RESULTADO_INCIERTO` (y se intenta cancelar su job en el spooler solo si se confirma que no empezó). `PENDIENTE` se procesa normalmente.

## 5.5. Protección contra duplicados con la doble cola

Hay dos colas: la nuestra y la del spooler de Windows. Si la impresora está apagada, el spooler retiene el trabajo y lo imprimirá al volver; si nuestra app asumiera "falló" y reimprimiera, saldrían **dos comandas en cocina**. Por eso:

1. **Nunca hay reintentos automáticos después de que el spooler aceptó el trabajo.** Solo se reintenta (hasta 3 veces con espera creciente) cuando el trabajo **nunca se creó** (fallo de `OpenPrinter`/`StartDocPrinter`).
2. Antes de declarar `ERROR` por tiempo vencido, se intenta **cancelar el job** en el spooler y se confirma que desapareció sin haber empezado a imprimir. Si no se puede confirmar → `RESULTADO_INCIERTO`.
3. La reimpresión es **siempre una acción humana** y crea un `TrabajoImpresion` nuevo con `TipoImpresion = REIMPRESION`.
4. Procesamiento estrictamente secuencial: un trabajo a la vez, para no intercalar tickets.
5. Antes de reimprimir un trabajo en `RESULTADO_INCIERTO`, la UI debe advertir: "Puede que ya se haya impreso. ¿Reimprimir de todas formas?".

## 5.6. Herramienta de calibración física: `Comedor.PrintSpike`

Crea una aplicación de consola (Windows) que la persona ejecutará con la impresora conectada. Comandos:

- `listar` — lista las impresoras instaladas en Windows (nombre, puerto, driver, estado). Sirve para saber si la PR-200 aparece como puerto USB (`USB00x`) o COM.
- `texto` — imprime un texto simple.
- `acentos` — imprime `áéíóúñÑ¿¡üÜ` bajo varios `ESC t n` (0, 2, 3, 16, 19, 25…) etiquetando cada línea con el número, para identificar el code page correcto.
- `ancho` — imprime una regla (`1234567890` repetido) y una línea de `=` para medir cuántas columnas caben y comprobar el ancho útil.
- `negrita-doble` — prueba negrita, doble alto/ancho y alineaciones.
- `corte` — prueba corte parcial y total (`GS V 66 3`, `GS V 0`, `GS V 1`) y avance previo.
- `estado` — sondea 30 s el estado de la impresora y del último trabajo (para observar qué reporta el spooler).
- `ticket` — imprime un ticket de cocina de ejemplo completo con los valores actuales de configuración.
- `leer-estado-escpos` — intenta `DLE EOT n` (`10 04 01..04`) y `ReadPrinter` para ver si hay comunicación bidireccional.

Además, entrega `docs/calibracion-impresora.md`: lista de verificación donde la persona anota resultados (code page correcto, columnas, comando de corte, qué reporta el spooler con tapa abierta / sin papel / USB desconectado / impresora apagada a mitad de trabajo, si `ReadPrinter` funciona). **Tras ese reporte** se ajustan valores de `Printing` y, si hace falta, el transporte. No implementes verificación bidireccional ESC/POS hasta que el reporte demuestre que funciona.

---

# 6. Diseño funcional de la aplicación

## 6.1. Pantalla principal

Cuatro accesos: **PARA AQUÍ**, **PARA LLEVAR**, **ÓRDENES**, **VENTAS DEL DÍA**. Los dos primeros, más prominentes. Información operativa discreta: estado de conexión (con `/api/salud`), estado de la impresora (con `/api/impresion/estado`), cantidad de órdenes del día y total vendido.

## 6.2. Identificación del cliente

Sin mesas. El nombre del cliente es obligatorio (para aquí y para llevar) y es el identificador operativo; el número de comanda es el identificador definitivo. Cada cliente puede tener su propia orden y estado de pago. No se piden teléfonos ni direcciones.

## 6.3. Catálogo

Productos individuales con: Id, Nombre, Categoría, Unidad de venta, Precio vigente, Activo, Orden. Categorías como filtros discretos; la lista de productos es el elemento principal de la pantalla. Sin imágenes grandes.

## 6.4. Platos rápidos

Plantillas con componentes (producto + cantidad inicial). Al elegir una, sus componentes se agregan al carrito **como productos individuales**; el usuario puede aumentar cantidades, eliminar componentes, agregar otros productos y editar observaciones. Precio del plato rápido = suma de sus componentes. Sin recetas de inventario ni descuentos.

## 6.5. Carrito y revisión

Antes de confirmar se muestra: nombre, tipo de pedido, productos, cantidades, precios unitarios, subtotales, observaciones y total. Confirmación **explícita**. Tras confirmar, las líneas ya enviadas no se editan, borran ni cancelan. En comandas `SIN_PAGAR` con `CantidadPlatos == 1` se permite **agregar productos en rondas/adiciones** (ver 8.5 y 9.4), conservando intacto lo anterior y sin volver a cobrar empaque en pedidos `PARA_LLEVAR`. Si la comanda ya está pagada, tiene varios platos o el cliente quiere algo distinto, se crea una **nueva comanda**.

## 6.6. Comportamiento de la PWA

- Al abrir la pantalla de revisión se genera la **clave de idempotencia** (`crypto.randomUUID()`) y se guarda en `localStorage` junto con el borrador; se reutiliza en cualquier reintento hasta recibir respuesta definitiva. Tras éxito, se borra.
- Si la respuesta se pierde (timeout/red), la PWA consulta/reintenta con la **misma clave**; el servidor devuelve la comanda original (sin duplicar).
- El botón de confirmar se deshabilita mientras hay una solicitud en curso (anti doble toque).
- Tras confirmar, mostrar número de comanda y el estado de impresión **real** (pendiente / enviada / verificada / error / incierto); nunca "impreso" por haberse enviado.
- Service worker: precache del shell estático; **`/api` siempre a red** (no se crean órdenes sin conexión en la v1.x). Indicador visible de "sin conexión".
- Áreas táctiles ≥ 48 px, tipografía legible, sin zoom accidental, `manifest.webmanifest` con íconos, orientación vertical.
- Navegación sin recargas completas; listas paginadas; la impresión no bloquea la interfaz.

## 6.7. Clientes con crédito autorizado
- Solo los clientes registrados y activos en `ClienteCredito` pueden recibir crédito. La lista se administra con PIN desde Administración.
- En **Nuevo pedido** el nombre del cliente es texto libre y no se ofrece la opción de crédito. El crédito se asigna después desde **Órdenes → detalle** de una comanda `SIN_PAGAR` con **Pasar a crédito**, eligiendo un cliente activo; el servidor valida existencia y actividad y asigna `EstadoPago = A_CREDITO`. El endpoint `POST /api/comandas` conserva `clienteCreditoId` opcional para clientes externos.
- Desde **Órdenes → detalle** una comanda `SIN_PAGAR` puede pasarse a crédito con **Pasar a crédito** eligiendo obligatoriamente un cliente activo; no se acepta texto libre.
- El apartado **Créditos** lista los clientes con su saldo pendiente y permite consultar movimientos, registrar abonos parciales o **Liquidar todo** (sin PIN, con confirmación explícita e `Idempotency-Key`) y, opcionalmente, imprimir un comprobante de forma manual.
- Los abonos se anulan únicamente con PIN desde Administración/Créditos; nunca se borran físicamente.

## 6.8. Gastos misceláneos diarios
- En **Inicio** existe el acceso **GASTOS** (`#/gastos`). La pantalla permite registrar un gasto con **Concepto** (obligatorio, máximo 150 caracteres) y **Monto**, sin PIN.
- Muestra chips con hasta 8 conceptos recientes/frecuentes para agilizar la captura, un selector de fecha operativa (por defecto la fecha actual del servidor) y el listado de gastos del día con hora, concepto, monto y estado.
- El registro usa `Idempotency-Key`/`claveIdempotencia` y deshabilita el botón mientras envía, de modo que un doble toque o reintento no duplica el gasto.
- Los gastos anulados siguen visibles marcados como **ANULADO** (con fecha y motivo si existen), pero no suman al total del día.
- La anulación exige PIN administrativo y un motivo opcional; nunca elimina físicamente el gasto.
- **Ventas del día** muestra las tarjetas **Gastos del día** y **Neto (Ventas - Gastos)**, y el detalle de gastos vigentes debajo de los productos vendidos.

---

# 7. Modelo de datos

Precios como **enteros en centavos de Córdoba**. Fechas de creación/pago/impresión en **UTC ISO-8601**; `FechaOperativa` como fecha local de Managua `yyyy-MM-dd`. Claves foráneas activas (`PRAGMA foreign_keys=ON`), SQLite en modo **WAL** con `busy_timeout`.

**Categoria**: Id, Nombre, Orden, Activa.

**Producto**: Id, CategoriaId, Nombre, Unidad, PrecioCentavos, Activo, Orden.

**PlantillaPedido**: Id, Nombre, Activa, Orden.

**PlantillaPedidoDetalle**: Id, PlantillaId, ProductoId, Cantidad.

**Comanda**: Id (GUID), FechaOperativa, NumeroDiario, TipoPedido (`PARA_AQUI`/`PARA_LLEVAR`), NombreCliente, ObservacionesGenerales, ClienteCreditoId (opcional, FK Restrict), FechaCreacion, TotalCentavos, CantidadPlatos, CargoEmpaqueCentavos, EstadoPago (`SIN_PAGAR`/`A_CREDITO`/`PAGADA`), FechaPago, ClaveIdempotencia, HuellaSolicitud.
Restricciones: único (FechaOperativa, NumeroDiario); único ClaveIdempotencia; nombre obligatorio; total calculado por el servidor. `ClienteCreditoId != null` identifica históricamente una comanda de crédito aunque ya esté `PAGADA`.

**DetalleComanda**: Id, ComandaId, NumeroRonda (default `1`), ProductoId, NombreProducto (histórico), Cantidad, PrecioUnitarioCentavos (histórico), SubtotalCentavos, Observaciones.

**TrabajoImpresion**: Id (GUID), ComandaId (nullable), ClienteCreditoId (nullable, FK Restrict), NumeroIntento, NumeroRonda (default `1`), TipoImpresion (`ORIGINAL`/`REIMPRESION`/`ADICION`/`REPORTE_DIARIO`/`COMPROBANTE_CREDITO`), Estado, FechaCreacion, FechaEnvio, FechaResultado, MensajeError, IdTransporte, FechaReporte.

**AdicionComanda**: Id (GUID), ComandaId, NumeroRonda, ClaveIdempotencia (único), HuellaSolicitud, SubtotalCentavos, FechaCreacion, TrabajoImpresionId (único). Registra cada ronda de productos agregada a una comanda existente; `ClaveIdempotencia` es única a nivel de adiciones para evitar duplicados.

**ClienteCredito**: Id, Nombre (obligatorio, máx. 80, único), Nota (opcional, máx. 150), Activo, FechaCreacion. No se elimina físicamente si tiene historial.

**AbonoCredito**: Id (GUID), ClienteCreditoId (FK), MontoCentavos (> 0), Nota (opcional, máx. 200), FechaCreacion, FechaOperativa, ClaveIdempotencia (único), HuellaSolicitud, Anulado, FechaAnulacion, MotivoAnulacion (opcional). Los abonos anulados se conservan con `Anulado = true`.

**GastoMiscelaneo**: Id (GUID), FechaOperativa (string `yyyy-MM-dd`, índice), FechaCreacion (UTC), Concepto (obligatorio, máx. 150), MontoCentavos (> 0, check en BD), ClaveIdempotencia (único, máx. 100), HuellaSolicitud (SHA-256), Anulado, FechaAnulacion (opcional), MotivoAnulacion (opcional, máx. 200). Los gastos nunca se eliminan; los anulados se conservan marcados con `Anulado = true`.

**Configuración de administración**: PIN administrativo almacenado como **hash con sal** (PBKDF2), nunca en claro.

Restricciones generales: las órdenes confirmadas no se eliminan; los productos con historial no se eliminan físicamente (solo se desactivan); los precios históricos no cambian; los trabajos de impresión se conservan; la numeración corre dentro de una transacción; todo con claves foráneas.

---

# 8. Reglas de negocio

## 8.1. Numeración
Consecutiva por día (001, 002, …), reiniciada al cambiar la fecha operativa de Nicaragua (respetando `HoraCorteOperativo`). Asignada por el servidor dentro de una transacción. Como hay un único proceso servidor, protege la creación con un **bloqueo asíncrono en proceso** además de la restricción única de base de datos, y reintenta ante conflicto. El GUID es el identificador permanente.

## 8.2. Precios y totales
`Total = Σ (cantidad × precio unitario)` en enteros. El servidor **recalcula todo** con los precios vigentes de la base; nunca confía en importes del navegador. Valida: productos existentes y activos, cantidades enteras ≥ 1 con un máximo razonable, longitud de textos, nombre no vacío.

## 8.3. Precios históricos
Cada detalle guarda nombre y precio vigentes al crear la orden. Cambios posteriores del catálogo no afectan órdenes existentes.

## 8.4. Estado de pago y crédito
Estados: `SIN_PAGAR`, `A_CREDITO` y `PAGADA`. Toda orden nace `SIN_PAGAR`, salvo que se cree con un `ClienteCreditoId` activo, en cuyo caso nace `A_CREDITO`. Marcar como pagada una comanda `SIN_PAGAR` registra `FechaPago` y es idempotente; no existe la acción "des-pagar" general.

Para clientes autorizados de `ClienteCredito`:
- Solo se puede asignar crédito a un cliente existente y activo; nunca a texto libre ni a un cliente inactivo. Crear/editar/activar/desactivar clientes requiere PIN administrativo.
- Una comanda `SIN_PAGAR` puede pasarse a crédito con `PUT /api/comandas/{id}/credito`; queda `A_CREDITO`, con `ClienteCreditoId` y sin `FechaPago`. Una comanda `PAGADA` o ya asignada a crédito se rechaza con `409`.
- El saldo pendiente del cliente es `total de comandas con ClienteCreditoId − total de abonos vigentes (Anulado = false)`.
- Cada abono (`MontoCentavos > 0`, `<= saldo pendiente`) es idempotente por `Idempotency-Key`/`ClaveIdempotencia`; misma clave y huella devuelve el abono original (`200`), huella distinta `409`.
- Tras cualquier cambio en la cuenta (comanda a crédito, adición a comanda `A_CREDITO`, abono o anulación) se recalcula el estado de las comandas del cliente en la misma transacción y en orden FIFO (`FechaCreacion`, `NumeroDiario`): las cubiertas por los abonos vigentes quedan `PAGADA` con `FechaPago` igual a la fecha del último abono que las cubrió; las pendientes quedan `A_CREDITO` con `FechaPago = null`.
- Los abonos nunca se borran: la anulación con PIN marca `Anulado = true`, `FechaAnulacion` y `MotivoAnulacion`, y recalcula FIFO; las comandas que dejan de estar cubiertas vuelven a `A_CREDITO`.
- Las comandas `A_CREDITO` con `CantidadPlatos == 1` permiten adiciones como las `SIN_PAGAR`; las adiciones suman al total y al saldo del cliente y no recobran empaque.
- El comprobante de crédito se imprime únicamente de forma manual y opcional; nunca es automático.

## 8.5. Órdenes definitivas y adiciones
Las líneas ya confirmadas de una comanda no se editan, borran ni cancelan; no existen endpoints de edición o cancelación de líneas. Como excepción controlada, en comandas `SIN_PAGAR` con `CantidadPlatos == 1` se permite agregar productos en rondas/adiciones: solo se insertan líneas nuevas con el precio vigente, las líneas originales permanecen intactas y el total se incrementa por el subtotal agregado. Si la comanda original es `PARA_LLEVAR`, la adición **no** modifica `CargoEmpaqueCentavos` ni vuelve a cobrar empaque. Las comandas `PAGADA` o con `CantidadPlatos > 1` rechazan adiciones con `409 Conflict`.

## 8.6. Gastos misceláneos
- Un gasto solo requiere `Concepto` (obligatorio, 1 a 150 caracteres, sin caracteres de control, recortado) y `MontoCentavos > 0`; no se aceptan campos adicionales para fechas ni totales.
- El servidor asigna `FechaOperativa` y `FechaCreacion` con la fecha/hora oficial del comedor (`RelojComedor`); el cliente no las envía.
- El registro no pide PIN, pero exige `Idempotency-Key` o `claveIdempotencia` (máx. 100). Se serializa con `BloqueoComedor.Comandas`: misma clave y misma huella (concepto + monto) devuelve `200` con el gasto original; huella distinta devuelve `409`; datos inválidos o sin clave devuelven `400`; un gasto nuevo responde `201`.
- `GET /api/gastos?fecha=` (sin fecha usa la fecha operativa actual) devuelve todos los gastos de la fecha, incluidos los anulados, el total de gastos vigentes y hasta 8 conceptos recientes distintos no anulados.
- La anulación requiere PIN administrativo y es idempotente: marca `Anulado = true`, `FechaAnulacion` y `MotivoAnulacion` opcional (máx. 200); nunca borra el registro. Repetirla devuelve el mismo gasto sin cambiar la fecha original de anulación.
- El reporte diario mantiene `TotalCentavos` de ventas sin cambios y agrega `Gastos` (solo vigentes), `TotalGastosCentavos` y `NetoCentavos = TotalCentavos - TotalGastosCentavos` (puede ser negativo).
- El ticket de reporte solo agrega la sección de gastos cuando hay gastos vigentes; sin gastos conserva exactamente el formato anterior.

---

# 9. Ciclo de vida de una comanda

## 9.1. Registro
1. La PWA envía la solicitud con la clave de idempotencia.
2. El servidor valida productos, precios y datos.
3. Calcula el total y asigna el número diario.
4. En **una sola transacción**: guarda comanda + detalles + crea el `TrabajoImpresion` en `PENDIENTE`.
5. Responde `201` con id, número, total, estado de pago y estado de impresión (`PENDIENTE`).
6. La cola de impresión procesa el trabajo en segundo plano.

## 9.2. Idempotencia
Misma clave + misma huella → devolver la comanda original (`200`) sin crear otra ni otro trabajo. Misma clave + huella distinta → `409`. Si la conexión se cae después de guardar y antes de responder, el cliente recupera la operación con la misma clave. Las adiciones usan el mismo principio en `AdicionComanda.ClaveIdempotencia`: misma clave + misma huella → `200` con la adición original sin duplicar líneas ni trabajos; huella distinta → `409`. Los abonos usan `AbonoCredito.ClaveIdempotencia` (única) y `HuellaSolicitud` (cliente, monto y nota): misma clave y huella → `200` con el abono original y sin duplicar saldo; huella distinta → `409`.

## 9.3. Reimpresiones
Mantienen el número de comanda, no modifican la venta, crean un trabajo nuevo (`REIMPRESION`, `NumeroIntento` +1) y se imprimen con la marca visible **REIMPRESIÓN**. La reimpresión imprime la comanda completa actualizada, incluidas las adiciones. Nunca automáticas (ver 5.5).

## 9.4. Adiciones por rondas
1. La PWA abre el modo adición para una comanda `SIN_PAGAR` con `CantidadPlatos == 1` (si no cumple, no muestra la opción).
2. El cliente agrega productos usando el catálogo, platos rápidos y opciones de preparación habituales; el panel muestra solo los ítems nuevos y no suma empaque.
3. La PWA guarda un borrador y clave de idempotencia propios de la adición en `localStorage`.
4. `POST /api/comandas/{id}/adiciones` valida comanda, pago, cantidad de platos, productos activos y opciones de preparación.
5. En una transacción: calcula `max(NumeroRonda) + 1`, inserta los nuevos `DetalleComanda` con esa ronda, actualiza `TotalCentavos` sin tocar `CargoEmpaqueCentavos`, registra `AdicionComanda` y crea un `TrabajoImpresion` `ADICION`/`PENDIENTE` con `NumeroRonda` y `NumeroIntento` máximo + 1; luego notifica a la cola.
6. La PWA muestra el número de comanda, el estado de impresión de la adición y permite volver a la comanda o al inicio.

## 9.5. Créditos y abonos
1. Un cliente activo de `ClienteCredito` se elige al crear una comanda (nace `A_CREDITO`) o al ejecutar **Pasar a crédito** sobre una comanda `SIN_PAGAR`.
2. La comanda conserva `ClienteCreditoId` como referencia histórica aunque luego pase a `PAGADA`.
3. Un abono parcial o una liquidación total se registran sin PIN con confirmación explícita e `Idempotency-Key`; si la red falla, el reintento reutiliza la misma clave para recuperar el abono original sin duplicarlo.
4. En la misma transacción del abono (o anulación, o adición a una comanda `A_CREDITO`) se ejecuta la sincronización FIFO de estados de todas las comandas del cliente.
5. La anulación de un abono requiere PIN administrativo, marca `Anulado = true` con fecha/motivo y recalcula FIFO; nunca elimina el registro.
6. El comprobante de crédito se encola solo mediante acción manual desde la cuenta del cliente.

## 9.6. Registro y anulación de gastos
1. La PWA envía concepto, monto y clave de idempotencia a `POST /api/gastos`; si la red falla, el reintento reutiliza la misma clave para recuperar el gasto original sin duplicarlo.
2. El servidor valida, asigna fecha operativa y fecha de creación, y guarda el gasto dentro del bloqueo compartido.
3. El gasto aparece en el listado y suma al total del día; también se refleja en Ventas del día y en el reporte impreso.
4. Para anularlo, la PWA solicita PIN administrativo, motivo opcional y llama a `POST /api/admin/gastos/{id}/anular`; el gasto queda marcado como anulado y deja de sumar, sin borrarse.

---

# 10. API REST

Validar parámetros, limitar resultados (paginación), devolver errores estructurados (`ProblemDetails` con código interno y mensaje en español).

## 10.1. Catálogo
`GET /api/categorias` · `GET /api/productos` (activos) · `GET /api/plantillas`

## 10.2. Comandas
`POST /api/comandas` (cabecera `Idempotency-Key` o campo en el cuerpo; admite `clienteCreditoId` opcional para crear `A_CREDITO`) · `POST /api/comandas/{id}/adiciones` (cabecera `Idempotency-Key` o campo `claveIdempotencia`, con `lineas`; permite `SIN_PAGAR` o `A_CREDITO` con `CantidadPlatos == 1`) · `PUT /api/comandas/{id}/credito` (cuerpo `{ clienteCreditoId }` obligatorio; solo desde `SIN_PAGAR`, cliente activo) · `GET /api/comandas?fecha=&estadoPago=&q=&pagina=` (filtra `SIN_PAGAR`, `A_CREDITO` o `PAGADA`) · `GET /api/comandas/{id}` · `GET /api/comandas/por-numero/{fecha}/{numero}` · `PUT /api/comandas/{id}/pago`

La adición responde `201 Created` al crear una ronda nueva y `200 OK` con `reutilizada=true` cuando repite la misma clave y huella; una clave con huella distinta devuelve `409 Conflict`, igual que una comanda pagada o con varios platos. No existen endpoints de modificación ni cancelación de líneas.

Créditos públicos (sin PIN):
- `GET /api/creditos/clientes` (lista con saldo pendiente, órdenes pendientes y última actividad; `?activos=true` para el selector de pedidos).
- `GET /api/creditos/clientes/{id}` (detalle con cargos, abonos y totales).
- `POST /api/creditos/clientes/{id}/abonos` (cabecera `Idempotency-Key` o campo `claveIdempotencia`, `montoCentavos`, `nota`; valida saldo y recalcula FIFO).
- `POST /api/creditos/clientes/{id}/imprimir` (encola manualmente un `COMPROBANTE_CREDITO`).

Créditos administrativos (protegidos por PIN bajo `/api/admin/*`):
- `GET|POST /api/admin/creditos/clientes` y `PUT /api/admin/creditos/clientes/{id}` (crear/editar nombre, nota y activo).
- `POST /api/admin/creditos/abonos/{abonoId}/anular` (anular con motivo opcional y recalcular FIFO).

Gastos misceláneos:
- `GET /api/gastos?fecha=` (fecha opcional, por defecto la fecha operativa actual; devuelve gastos, total vigente y hasta 8 conceptos recientes).
- `POST /api/gastos` (cabecera `Idempotency-Key` o campo `claveIdempotencia`, `concepto`, `montoCentavos`; `201` nuevo, `200` reintento idempotente, `409` clave con datos distintos, `400` validación).
- `POST /api/admin/gastos/{id}/anular` (protegido por PIN; cuerpo opcional `{ motivo }`; idempotente, sin borrado físico).

## 10.3. Impresión
`GET /api/impresion/estado` (transporte, nombre de impresora, salud, cola pendiente, último trabajo) · `GET /api/impresion/comanda/{id}` (trabajos y estados) · `POST /api/impresion/comanda/{id}/reimprimir`

## 10.4. Reportes
`GET /api/reportes/ventas-diarias?fecha=` · `POST /api/reportes/ventas-diarias/imprimir?fecha=` (solicitar impresión es una acción con efecto: usa POST; la v1.0 listaba GET, se corrige aquí). El reporte incluye `TotalCreditoGeneradoCentavos` (comandas con `ClienteCreditoId` de esa fecha operativa) y `TotalAbonosCreditoCentavos` (abonos vigentes con esa `FechaOperativa`), además de las ventas totales y productos. También incluye `Gastos` (gastos vigentes de la fecha, ordenados por creación), `TotalGastosCentavos` y `NetoCentavos = TotalCentavos - TotalGastosCentavos`; `TotalCentavos` sigue siendo solo el total de ventas.

## 10.5. Salud y administración
`GET /api/salud`. Protegido por PIN (token de sesión corto en cabecera, límite de intentos): `POST /api/admin/login`; CRUD de categorías, productos (incluye cambiar precio y activar/desactivar) y plantillas (con componentes) bajo `/api/admin/*`; `GET /api/admin/estado` (versión, uptime, tamaño de BD, último respaldo, salud de impresora); `POST /api/admin/impresion/prueba` (ticket de prueba); `POST /api/admin/respaldo` (respaldo inmediato).

---

# 11. Tickets (ESC/POS)

Generados por `TicketRenderer` respetando `Columns`. Texto codificado con el code page configurado (verificar tildes/ñ).

**Ticket de cocina:** nombre del establecimiento; **número de comanda grande**; fecha y hora locales; tipo de pedido (PARA AQUÍ / PARA LLEVAR, destacado); nombre del cliente; líneas `cantidad x producto` con sus observaciones debajo; observaciones generales; **total general discreto al final**; marca "COMANDA DE COCINA"; avance y corte. **Sin precios individuales.**

**Reimpresión:** idéntico, con la marca **REIMPRESIÓN** visible arriba; imprime la comanda completa actualizada, incluidas las adiciones.

**Ticket de adición:** se envía solo con los ítems nuevos de la ronda. Encabezado destacado `*** AGREGADO A COMANDA {Número} ***` y `ADICIÓN #{NumeroRonda}`; fecha y hora de la adición; tipo de pedido; cliente; líneas `cantidad x producto` con observaciones únicamente de esa ronda; `Subtotal adición`; `Nuevo total comanda` acumulado; marca al pie `ADICIÓN A COCINA`; avance y corte. No repite los artículos originales.

**Comprobante de crédito (impresión manual opcional):** encabezado del establecimiento; título **COMPROBANTE DE CRÉDITO**; fecha/hora; cliente y nota; último abono vigente si existe (monto, fecha y nota); saldo pendiente actual; marca de fin; avance y corte. Solo se envía a la cola por acción manual desde la cuenta del cliente, nunca de forma automática.

**Reporte diario (impresión manual):** establecimiento; fecha; cantidad de órdenes; por producto: cantidad, precio unitario, subtotal; total general. Distinto de una comanda y sin crear órdenes. Si hay gastos vigentes, después de `TOTAL GENERAL` imprime `GASTOS DEL DÍA`, cada `Concepto` con su monto, `TOTAL GASTOS` y `NETO (VENTAS - GASTOS)`; sin gastos vigentes conserva el formato original sin esa sección.

Ejemplo orientativo a 48 columnas (ajusta al valor calibrado):

```
        NOMBRE DEL COMEDOR
------------------------------------------------
COMANDA 012                  07/12/2026 08:41
PARA AQUÍ
Cliente: Peña
------------------------------------------------
1 x Porción de gallopinto
1 x Salchicha parrillera
2 x Pan
    - sin mantequilla
1 x Café
------------------------------------------------
Obs: servir rápido
                                TOTAL C$ 120.00
```

---

# 12. Administración

Sección separada del flujo normal, protegida por **PIN**: categorías, productos (crear, editar, precio, activar/desactivar), platos rápidos y sus componentes, estado del servidor, configuración y prueba de impresión. Los productos con historial no se eliminan físicamente. Datos de ejemplo (catálogo demostrativo con los productos mencionados en la spec) solo en modo desarrollo y **marcados como DEMO**; no inventes precios reales.

---

# 13. Seguridad, respaldos y disponibilidad

- HTTPS con certificado emitido por una **CA local** propia; script `scripts/nuevo-certificado-local.ps1` (CA + certificado de servidor con SAN para nombre e IP) y guía para instalar la CA en Android. Kestrel lee el PFX desde `C:\ProgramData\Comedor\certs`.
- Validación estricta de todas las solicitudes; CORS cerrado al origen propio; sin endpoints innecesarios.
- Restringir conexiones entrantes: regla de firewall de Windows solo para el puerto de la API y solo desde la red local.
- PIN administrativo con hash y límite de intentos. Sin credenciales en el repositorio ni en logs.
- **Respaldo diario automático** de SQLite con la API de respaldo consistente (`SqliteConnection.BackupDatabase` o `VACUUM INTO`), nunca copiando el archivo vivo. Conservar varias versiones (p. ej. 14 diarias) en carpeta distinta a la BD activa, con opción de copia a USB/otra ubicación configurable. Script de **restauración** y prueba de restauración documentada.
- Logs estructurados con rotación; los errores de impresión quedan en `MensajeError` y en el log.

---

# 14. Estructura del proyecto

```text
ComedorApp/
├── src/
│   ├── Comedor.Api/
│   │   ├── Controllers/  Services/  Data/  Entities/  DTOs/
│   │   ├── Printing/          (EscPosBuilder, TicketRenderer, IPrinterTransport,
│   │   │                       WindowsSpoolerTransport, FileTransport, PrintQueueService)
│   │   ├── Reports/  BackgroundServices/  Program.cs
│   ├── Comedor.PrintSpike/     (herramienta de calibración, sección 5.6)
│   └── Comedor.Pwa/
│       ├── src/ (components, pages, services, styles, models, main.ts)
│       ├── public/ (icons, manifest.webmanifest)
│       └── index.html
├── tests/
│   ├── Comedor.Api.Tests/      (xUnit; unitarias e integración con WebApplicationFactory)
│   └── Comedor.Pwa.Tests/      (Vitest, lógica del carrito y cliente API)
├── scripts/                    (instalar-servicio.ps1, nuevo-certificado-local.ps1,
│                                respaldar.ps1, restaurar.ps1)
├── docs/
│   ├── especificacion-tecnica.md   (este documento)
│   ├── calibracion-impresora.md
│   └── manual-operativo.md
└── README.md
```

La estructura puede ajustarse, pero se conserva la separación entre interfaz, API, persistencia e impresión.

---

# 15. Plan de implementación

**Sprint 1 — Solución base e impresión USB.** Crear la solución, `Comedor.PrintSpike`, `EscPosBuilder`, `TicketRenderer`, `IPrinterTransport` con `WindowsSpoolerTransport`, `FileTransport` y `FakeTransport`, `docs/calibracion-impresora.md`. *Criterio:* pruebas unitarias de generación de bytes y de la máquina de estados con `FakeTransport` en verde; la herramienta compila y se entrega para la prueba física. **El cierre real del sprint requiere el reporte de calibración de la persona**; mientras llega, continúa con el Sprint 2 usando `FileTransport`.

**Sprint 2 — Backend y persistencia.** Entidades, SQLite (WAL, FK, migraciones), catálogo, plantillas, numeración diaria, creación de comandas con idempotencia, cola persistente, `PrintQueueService` con recuperación al iniciar, endpoints de 10.1–10.3. *Criterio:* registrar y recuperar órdenes sin duplicaciones, incluso con envíos concurrentes de la misma clave y reinicio del servidor (pruebas automáticas).

**Sprint 3 — PWA y registro de pedidos.** Pantalla principal, identificación, categorías, productos, platos rápidos, carrito, observaciones, revisión, confirmación, idempotencia en cliente, service worker. *Criterio:* crear órdenes completas desde el teléfono (probado en Chrome Android o emulación) y recuperar tras corte de red.

**Sprint 4 — Órdenes y pagos.** Historial, búsqueda por número/nombre, detalle, estado de impresión, reimpresión con advertencia, marcar pagada, filtros pagadas/sin pagar. *Criterio:* consultar cualquier orden y actualizar su pago.

**Sprint 5 — Reportes.** Resumen diario, agrupación por producto, impresión del reporte. *Criterio:* el reporte coincide con la suma de las comandas (pruebas) y se imprime sin crear órdenes.

**Sprint 6 — Despliegue y pruebas operativas.** Servicio de Windows, HTTPS local con CA y prueba de nombre/certificado en Android, instalación de la PWA, respaldos y restauración, administración con PIN, pruebas de desconexión (Wi-Fi, USB, impresora apagada, sin papel), pruebas de carga operativa, modo dedicado Android, `manual-operativo.md`. *Criterio:* operar un día completo sin pérdida de comandas ni inconsistencias en los totales.

---

# 16. Decisiones que no deben cambiarse sin autorización

- Una única PWA para Android y un único dispositivo de registro.
- Una laptop Windows como servidor local.
- SQLite como almacenamiento central.
- **Impresora AON PR-200 por USB** a la laptop, vía capa de transporte intercambiable (spooler RAW por defecto).
- Órdenes identificadas por nombre y número.
- Productos individuales como base; platos rápidos como plantillas de componentes.
- Registro definitivo **antes** de imprimir.
- Precios históricos inmutables y aritmética entera en centavos.
- Estados de impresión independientes del estado de la comanda; sin reintentos automáticos tras aceptación por el spooler.
- Control de pago PAGADA / SIN_PAGAR / A_CREDITO, con créditos y abonos como extensión aprobada.
- Sin cancelaciones ni modificaciones tras confirmar.
- Reportes exclusivos del comedor; sin inventario ni facturación fiscal. Los módulos de créditos y gastos misceláneos son extensiones aprobadas.

---

# 17. Aceptación y entrega

## 17.1. Escenarios de aceptación (v1.0 completa cuando se demuestren todos)

1. Crear orden para aquí. 2. Crear orden para llevar. 3. Registrar productos individuales. 4. Agregar platos rápidos. 5. Modificar cantidades antes de confirmar. 6. Totales correctos. 7. Precios históricos conservados. 8. Numeración consecutiva. 9. Guardar antes de imprimir. 10. Imprimir comandas automáticamente por la PR-200. 11. Identificar errores de impresión (sin papel, tapa abierta, impresora apagada/USB desconectado) y reflejarlos en el estado. 12. Recuperar órdenes tras interrupción de conexión. 13. Evitar duplicados por doble envío **y por doble cola (spooler)**. 14. Consultar órdenes anteriores. 15. Marcar como pagadas. 16. Consultar sin pagar. 17. Reportes diarios correctos. 18. Imprimir reportes sin crear órdenes. 19. Recuperar la base desde una copia. 20. Reiniciar el servidor sin perder información ni generar impresiones duplicadas.

## 17.2. Informe al terminar cada sprint

Entrega, en este orden y de forma breve: (1) qué se implementó; (2) cómo ejecutarlo y probarlo; (3) pruebas automáticas y su resultado; (4) **pendientes que requieren verificación física o decisión humana** (con instrucciones exactas); (5) desviaciones o supuestos tomados; (6) riesgos detectados.

## 17.3. Definición de éxito

El personal deja el papel y registra los pedidos desde Android; cocina recibe sus comandas impresas en la PR-200; el propietario consulta órdenes, identifica quién ha pagado y conoce las ventas del comedor sin depender de los tickets de cocina. La prioridad es una herramienta pequeña, confiable y útil, no el sistema comercial más completo.

**Fin del prompt — Comedor v1.1 (AON PR-200 / USB).**
