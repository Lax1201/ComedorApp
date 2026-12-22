# Manual operativo — ComedorApp

Sistema de comandas del comedor con PWA para Android, API local en Windows y una impresora
térmica **AON PR-200** conectada por USB a la laptop.

- **Servidor:** laptop Windows con la API `ComedorApi` como servicio y SQLite local.
- **Cliente:** un Android con Chrome, en la misma red Wi-Fi, con la PWA instalada.
- **Impresora:** AON PR-200 en cocina, a menos de 3 metros de la laptop por USB.

---

## 0. Instalación en un equipo nuevo (una sola vez)

### 0.1 Requisitos previos

- Windows 10/11, con PowerShell.
- **Git for Windows** para clonar el repositorio.
- **SDK de .NET 10** y **Node.js 24/npm** en el equipo donde se publica.
- Driver de la AON PR-200 e impresora conectada por USB.
- Una IP reservada por DHCP o un nombre DNS local para la laptop.
- Un Android con Chrome en la misma red Wi-Fi.
- El resultado publicado es self-contained: la laptop del negocio no necesita .NET ni Node
  para ejecutar; solo el equipo que compila/publica.

### 0.2 Clonar el repositorio

```powershell
cd C:\
git clone https://github.com/Lax1201/ComedorApp.git
cd ComedorApp
```

Si la carpeta ya existe, use esa copia. Si no tiene Git, descargue el ZIP del repositorio.

### 0.3 Instalar la impresora USB para todos los usuarios

Conecte la impresora, enciéndala y ponga papel de 80 mm. Instale el driver como administrador.
La impresora debe quedar **para todo el equipo**, no solo para el usuario, porque el servicio
corre como `LocalSystem`.

Use **Configuración > Bluetooth y dispositivos > Impresoras y escáneres > Agregar dispositivo**.
Si no aparece, agregue manualmente una impresora local usando el puerto **`USB001`** (o el
`USB00x` que Windows haya creado) y el driver de la AON PR-200.

También puede crearla desde PowerShell elevado, después de instalar el driver:

```powershell
Get-PrinterPort | Where-Object { $_.PortName -like 'USB*' }
Get-PrinterDriver | Format-Table Name

Add-Printer -Name "AON PR-200" -DriverName "NOMBRE EXACTO DEL DRIVER" -PortName "USB001"

Get-Printer -Name "AON PR-200" | Format-List Name, DriverName, PortName, PrinterStatus
```

- El nombre **`AON PR-200`** debe coincidir con `Printing:PrinterName`.
- Imprima una página de prueba de Windows desde las propiedades de la impresora.
- El puerto esperado es `USB00x`. Si solo aparece como `COMx` o no aparece, el transporte
  `WindowsSpooler` actual no podrá usarlo; anótelo y no invente otra configuración.
- Si la impresora está instalada solo para un usuario, el servicio no la verá. Reinstálela para
  todos o use `-Cuenta` al instalar el servicio.

### 0.4 Publicar la API y la PWA

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publicar-produccion.ps1
```

Requiere .NET 10, Node 24 y npm. Si la laptop no tiene Node, publique en otro equipo y copie
`C:\Comedor\publicado` completo. El resultado queda en `C:\Comedor\publicado\api`.

### 0.4.1 Actualizar una instalación ya publicada (sin reinstalar certificados)

Para actualizar el sistema en la laptop del negocio y seguir usando la **misma URL HTTPS y el
mismo certificado que ya confía el Android** (normalmente `https://NOMBRE:5081`):

1. Detenga cualquier API de desarrollo (`dotnet run`) que esté usando el puerto 5080; el
   script también avisa si el puerto está ocupado.
2. Abra PowerShell **como administrador** y ejecute:

   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\publicar-y-reiniciar.ps1
   ```

El script respalda la base SQLite antes de arrancar, detiene el servicio `ComedorApi`, publica
la API y la PWA en `C:\Comedor\publicado`, inicia el servicio y comprueba `/api/salud`. Al
arrancar se aplican automáticamente las migraciones pendientes. **No** modifica
`C:\ProgramData\Comedor\config` ni `certs` y **no** ejecuta `nuevo-certificado-local.ps1` ni
`instalar-servicio.ps1`: la URL, el puerto y el certificado de Android siguen siendo los mismos.
En Android solo cierre y vuelva a abrir la PWA (recargue si es necesario) para actualizar el
Service Worker. Si desea probar el modo desarrollo aislado, use
`scripts\preparar-datos-dev.ps1` y los comandos de la sección de desarrollo del `README`; ese
modo no es el que usa el Android instalado.

### 0.5 Generar el certificado HTTPS local

Como administrador:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\nuevo-certificado-local.ps1 `
  -Nombre "comedor-laptop" -Ip 192.168.1.50
```

Use el nombre/IP que usará el Android. El script crea una CA local y un certificado con SAN para
el nombre, la IP, `localhost` y `127.0.0.1`, instala la CA en Windows y escribe
`C:\ProgramData\Comedor\config\https.json`. Si cambia la IP, regenere el certificado y reinstale
la CA en el Android.

### 0.6 Instalar el servicio de Windows y firewall

Como administrador:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\instalar-servicio.ps1
```

El script pide el PIN administrativo inicial, registra `ComedorApi` como servicio automático,
crea la regla de firewall para HTTPS 5081 desde la subred local y verifica la API. Si la
impresora está instalada para un usuario, use `-Cuenta "EQUIPO\usuario"` o instálela para todos.

### 0.7 Instalar la CA y la PWA en Android, y configurar el catálogo

1. Instale la CA y la PWA siguiendo la sección 8 de este manual.
2. Entre a **Administración** con el PIN.
3. Cree categorías, productos, precios y platos rápidos. La base de producción arranca vacía.
4. Registre una comanda de prueba y verifique la impresión.

### 0.8 Comprobaciones finales

```powershell
Get-Service ComedorApi
Invoke-RestMethod http://127.0.0.1:5080/api/salud
Invoke-RestMethod http://127.0.0.1:5080/api/impresion/estado
```

La salud de la impresora debe ser `Ok`. Desde el Android use `https://NOMBRE:5081` o
`https://IP:5081`; nunca `localhost` ni el puerto 5080. El HTTP 5080 es solo para diagnóstico
local en la laptop.

---

## 1. Encendido y verificación diaria

1. Encienda la laptop, el router Wi-Fi y la impresora.
2. Confirme que la impresora tenga rollo de 80 mm, la tapa cerrada y el cable USB conectado.
3. Abra la PWA en el Android. En la barra superior deben verse:
   - **En línea** (servidor disponible).
   - **Impresora OK** (o el estado que reporte Windows).
4. En Inicio se muestran las órdenes y el total vendido del día.
5. Si el servidor no aparece, revise que el servicio `ComedorApi` esté iniciado en la laptop.

En la laptop, como administrador:

```powershell
Get-Service ComedorApi
Get-Printer | Format-Table Name, DriverName, PortName, PrinterStatus
```

Los datos están en `C:\ProgramData\Comedor\`:

- `comedor.db`: base de datos.
- `media\productos\`: fotos de productos subidas desde Administración (fuera de SQLite).
- `backups\`: respaldos diarios de SQLite.
- `logs\`: registros con rotación.
- `certs\` y `config\`: certificados y configuración sensible.

---

## 2. Registrar un pedido

1. Gire el teléfono Android a **horizontal** (recomendado para registrar pedidos) o déjelo en
   vertical: la PWA sigue la orientación del sensor (`orientation: any`) y ofrece el diseño de
   respaldo vertical. En Inicio toque **PARA AQUÍ** o **PARA LLEVAR**.
2. En la cabecera compacta escriba el **nombre del cliente** como texto libre. Es obligatorio.
   En Nuevo pedido ya no hay opción de crédito: si la comanda es a crédito, primero regístrela
   normalmente y luego, en **Órdenes → detalle** de una comanda `SIN_PAGAR`, use **Pasar a
   crédito** y elija un cliente activo de la lista autorizada. Los clientes se gestionan en
   **Créditos** y en **Administración**.
3. Use los filtros horizontales **Todos**, las categorías reales (**Comidas, Cafés, Lácteos,
   Extras, Bebidas**) o **Rápidos** y toque las tarjetas de producto para agregarlas. La
   cuadrícula muestra primero los productos según su campo **Orden** (prioridad manual de
   popularidad) y tiene scroll vertical propio; cada tarjeta muestra foto o iniciales, nombre
   (máximo 2 líneas) y, si aplica, **Elegir preparación**. El precio no aparece en la tarjeta:
   se consulta en el panel derecho de la orden, el detalle y los tickets. La tarjeta se resalta
   y muestra un número cuando el producto ya está en la orden. Si el producto tiene **opciones
   de preparación**, la app pide elegir una antes de agregarlo (por ejemplo, huevos revueltos o
   enteros). Sin elegir una opción no se agrega la línea.
4. En **Rápidos** los platos rápidos aparecen como tarjetas dentro de la misma cuadrícula; sus
   componentes se agregan como productos individuales. Si un componente tiene opciones de
   preparación, se piden en orden. **Cancelar** cancela todo el plato rápido y no agrega ninguno
   de sus componentes.
5. La **orden actual** queda fija a la derecha con scroll propio; solo el catálogo y el carrito
   se desplazan, sin recorrer toda la página. En vertical se mantiene el panel superior como
   respaldo. La preparación elegida aparece debajo del producto en la orden y se imprime bajo la
   línea del ticket de cocina. Ajuste cantidades con − / +; al bajar de 1 a 0 el artículo se elimina.
   Use **Platos: − 1 +** para pedir varios platos iguales: el total y el empaque se multiplican;
   el ticket muestra `*** N PLATOS IGUALES ***` y la cantidad por plato.
6. Revise el **Total** en el pie del panel y toque **Confirmar pedido** una sola vez.
   Los pedidos **PARA LLEVAR** incluyen automáticamente **C$ 5.00 de empaque por plato**: el panel
   muestra `Empaque +C$ 5.00` o `Empaque (3 × C$ 5.00)` y el ticket y el detalle lo desglosan.
   El producto de catálogo **Empaque** quedó **desactivado** (movido a Extras, orden 999) para
   conservar el historial; el cargo automático de empaque para llevar sigue vigente y no depende
   de ese producto.
   El botón se deshabilita mientras envía. El selector **Comer aquí / Para llevar** de la parte
   superior permite cambiar el tipo antes de confirmar.
7. Si falta el nombre, la app lo avisa y lleva el foco al campo correspondiente.
8. La comanda se registra **antes** de imprimir y recibe un número diario.
9. La pantalla muestra el número y el estado de impresión real. El botón **Ver ticket** muestra
   una vista previa legible sin enviar nada a la impresora. El botón **Repetir para otro
   cliente** precarga los mismos artículos, preparaciones y cantidad de platos con el nombre
   vacío y una clave de idempotencia nueva.

Si más tarde el cliente pide más productos y la comanda sigue **SIN_PAGAR** con un solo plato,
puede usar **Órdenes → la comanda → Agregar productos**. Se creará una ronda nueva y un ticket
de adición independiente para cocina; si la comanda ya está pagada o tiene varios platos, debe
registrar una comanda nueva.

Si se corta la red durante la confirmación:

- El pedido queda guardado en el Android con la misma clave de idempotencia.
- Vuelva a intentar cuando haya conexión. No se duplicará.
- Si el servidor ya había registrado la comanda, la PWA recupera la comanda original.

No se pueden crear comandas sin conexión: la PWA siempre requiere el servidor local.

### Estados de impresión

| Estado | Significado |
|---|---|
| PENDIENTE | Registrada; espera turno en la cola. |
| EN_PROCESO | La API está entregando los bytes al spooler. |
| ENVIADO | El spooler aceptó el trabajo. **No significa que ya salió el papel.** |
| VERIFICADO | Se entregó a la impresora sin errores detectables. Revise igualmente el ticket. |
| ERROR | Con certeza no se imprimió. Se puede reimprimir manualmente. |
| RESULTADO_INCIERTO | Hay duda: pudo imprimirse o no. **Revise el ticket físico antes de reimprimir.** |

Nunca se muestra “impreso” solo porque el trabajo fue aceptado. La reimpresión automática no
existe.

---

## 3. Órdenes, pagos y reimpresiones

**Órdenes** muestra por defecto las comandas de la fecha operativa actual.

- Filtre por **pagadas / sin pagar / a crédito**.
- Busque por **número** o por **nombre**. La búsqueda por texto o número revisa todas las fechas.
- Toque una comanda para ver:
  - Cliente, tipo, fecha, total.
  - Productos (con observaciones históricas si existen) y, si aplica, la fila
    `Empaque para llevar` antes del total.
  - Historial de trabajos de impresión con sus estados y mensajes.
- **Marcar como PAGADA**: pide confirmación y registra la fecha del pago. Es idempotente. No se
  puede “des-pagar” en esta versión.
- **Reimprimir**: siempre es una acción manual. La app advierte especialmente cuando el estado
  es `VERIFICADO` o `RESULTADO_INCIERTO`; en este último caso puede que el ticket ya haya salido.
  La reimpresión lleva la marca **REIMPRESIÓN**.
- **Ver ticket**: muestra la vista previa del ticket de cocina sin usar la impresora.
- **Pasar a crédito**: aparece en comandas **SIN PAGAR**. Exige elegir un cliente activo de la
  lista autorizada; la comanda pasa a `A_CREDITO` (badge azul `CRÉDITO`) y se carga a esa cuenta.
- **Agregar productos**: aparece si la comanda está **SIN PAGAR** o **A_CREDITO** y tiene
  **un solo plato**. Abre Nuevo pedido en modo adición; los productos nuevos se envían a cocina en
  un ticket exclusivo de la ronda (`ADICIÓN #2`, `ADICIÓN A COCINA`), sin repetir los artículos
  originales. Las líneas ya enviadas no se editan; en pedidos para llevar no se vuelve a cobrar
  empaque. Cada línea agregada aparece en el detalle con la etiqueta `Adición #N`. Si la comanda
  es a crédito, el total agregado aumenta automáticamente el saldo del cliente.
- **Copiar a nuevo pedido**: precarga los productos activos de la comanda (divididos entre
  `cantidadPlatos`) en Nuevo pedido, deja el nombre vacío y avisa si algún producto ya no está
  activo. No modifica la comanda original.

No existen controles para editar ni cancelar líneas de una comanda confirmada. Si la comanda ya
está pagada, tiene varios platos o el cliente quiere algo distinto, se registra una **nueva
comanda**. Las adiciones solo aplican a comandas `SIN_PAGAR` o `A_CREDITO` de un plato y pueden
hacerse en varias rondas sucesivas; cada una conserva su propia clave de idempotencia y su propio
ticket.

### Si una impresión falla

1. Revise el estado en la comanda y el mensaje del trabajo.
2. `ERROR`: no se imprimió con certeza. Revise la impresora, el papel y el USB.
   Puede reimprimir desde la comanda.
3. `RESULTADO_INCIERTO`: no reimprima a ciegas. Mire la impresora, la cola de Windows y los
   tickets físicos. Si no hay ticket, use Reimprimir (la app mostrará la advertencia).
4. El sistema **no reenvía solo** un trabajo ya aceptado por el spooler. Esto evita duplicados.

Cola de Windows (como administrador):

```powershell
Get-PrintJob -PrinterName "AON PR-200"
Get-Printer -Name "AON PR-200" | Format-List Name, PrinterStatus, JobCount
```

---

## 4. Ventas del día y reporte

**Ventas del día** calcula el reporte con las comandas de la fecha seleccionada:

- Total vendido.
- Cantidad de órdenes.
- Por producto: cantidad, precio unitario histórico y subtotal; los pedidos para llevar
  aparecen agrupados como `Empaque para llevar`.
- Incluye todas las comandas de la fecha, pagadas o no; el estado de pago se consulta en Órdenes.
- Si un producto cambió de precio durante el día, pueden aparecer dos líneas con precios
  distintos; es correcto porque los precios históricos no se mezclan.

**Ver ticket del reporte** muestra la vista previa del ticket diario sin enviarlo a la impresora.
**Imprimir reporte** envía un `TrabajoImpresion` de tipo `REPORTE_DIARIO` a la misma impresora.
No crea órdenes. La impresión es manual y no se declara impresa hasta verificar el ticket.

Si hubo movimiento de crédito en la fecha se muestran además **Vendido a crédito** y **Abonos
cobrados hoy**.

Siempre se muestran **Gastos del día** y **Neto (Ventas - Gastos)**; los gastos vigentes de la
fecha aparecen listados debajo de los productos vendidos. El ticket del reporte incluye la
sección `GASTOS DEL DÍA`, `TOTAL GASTOS` y `NETO (VENTAS - GASTOS)` solo cuando hay gastos
vigentes.

---

## 4.1. Créditos

En Inicio, enlace **Créditos**. Muestra los clientes autorizados con su saldo pendiente actual.

- **Registrar abono**: en la cuenta del cliente escriba el monto (mayor que 0 y no mayor que el
  saldo) y una nota opcional; confirme en pantalla. No requiere PIN. Si falla la red, reintente:
  la app reutiliza la misma clave de idempotencia y no duplica el abono.
- **Liquidar todo**: registra un abono por el saldo pendiente completo, con confirmación explícita.
  Al cubrirse el total, las comandas del cliente pasan automáticamente a `PAGADA` en orden FIFO.
- **Historial**: muestra cronológicamente los cargos (con enlace a la comanda) y los abonos,
  incluyendo los anulados.
- **Imprimir comprobante**: botón discreto y manual; encola un ticket de resumen con el último
  abono y el saldo actual. Nunca se imprime automáticamente.
- **Anular abono**: requiere PIN administrativo y un motivo opcional; el abono no se borra, se
  marca como anulado y se recalculan el saldo y los estados FIFO de las comandas.

---

## 4.2. Gastos misceláneos

En Inicio, enlace **GASTOS** (`#/gastos`). Sirve para registrar salidas de efectivo del día sin
pedir PIN.

- **Registrar gasto**: escriba el **Concepto** (obligatorio, máximo 150 caracteres) y el
  **Monto** (mayor que cero), o toque uno de los chips de conceptos recientes. Toque **Registrar
  gasto**. Si falla la red, reintente con los mismos datos: la app reutiliza la misma clave de
  idempotencia y no duplica el gasto.
- **Fecha operativa**: por defecto muestra la fecha actual del servidor; puede cambiarla o tocar
  **Hoy** para consultar otro día. El registro siempre queda en la fecha operativa actual del
  servidor; no es posible registrar gastos en fechas pasadas o futuras desde la pantalla.
- **Lista y total**: muestra cada gasto con hora, concepto y monto, y el **Total de gastos del
  día** solo con los gastos vigentes. Los gastos anulados siguen apareciendo marcados como
  **ANULADO** (con fecha y motivo si existen), pero no suman al total.
- **Anular gasto**: requiere PIN administrativo y un motivo opcional. El gasto no se borra; se
  marca como anulado y el total, Ventas del día y el reporte impreso dejan de incluirlo.
- **Ventas del día** muestra **Gastos del día** y **Neto (Ventas - Gastos)**; el neto puede ser
  negativo si los gastos superan las ventas del día.

---

## 4.3. Catálogo, fotos de productos y uso en Android horizontal

### Catálogo reorganizado

- Las categorías activas son **Comidas, Cafés, Lácteos, Extras y Bebidas**, en ese orden. El
  catálogo se muestra primero por popularidad global (**Gallopinto** primero) y luego por
  categoría y nombre.
- **Empaque** quedó en **Extras**, **inactivo** y con orden 999: no aparece en el catálogo ni se
  puede vender, pero se conserva porque tiene historial en comandas anteriores. No lo reactive;
  el empaque para llevar se sigue cobrando automáticamente en pedidos `PARA LLEVAR`.

### Subir, reemplazar o quitar fotos (desde la laptop)

1. En la laptop abra la PWA y entre a **Administración** con el PIN.
2. En la pestaña **Productos**, cada producto existente muestra una miniatura o, si no tiene
   foto, un recuadro con sus iniciales. El formulario **Nuevo producto** también tiene un
   selector de imagen.
3. Toque **Seleccionar archivo** en la fila del producto (o en Nuevo producto) y elija una
   imagen **JPG, PNG o WebP** de hasta **2 MB**.
4. Toque **Guardar** (o **Crear producto**). La app guarda primero los datos del producto y
   después sube la imagen; si la imagen falla, el producto queda guardado y se muestra un aviso
   claro para corregir el archivo.
5. Para **reemplazar** una foto, seleccione otra imagen en la misma fila y vuelva a guardar: el
   archivo anterior se elimina automáticamente.
6. Para **quitar** la foto, use el botón **Quitar imagen** de la fila del producto. El campo
   queda vacío y en el teléfono se vuelve a mostrar el placeholder con iniciales.
- Las fotos se guardan en `C:\ProgramData\Comedor\media\productos` con nombre generado; no se
  guardan dentro de SQLite. El teléfono las descarga desde `/media/productos/...` y las conserva
  en caché hasta 30 días, por lo que un cambio de foto puede tardar en reflejarse si no se
  recarga la pantalla o se borra la caché del sitio.
- Si falta una foto, el archivo no carga o el producto es nuevo sin imagen, la tarjeta muestra
  automáticamente un **placeholder con las iniciales**; no bloquea el pedido. Si desea
  recuperarla, suba la imagen de nuevo desde Administración.

### Uso en el teléfono Android (horizontal o vertical)

- La PWA instalada usa `orientation: any`: puede girar el teléfono y la pantalla sigue al sensor.
  El diseño principal es **horizontal**; en vertical se usa el diseño de respaldo. En la primera
  apertura después de actualizar puede ser necesario cerrar y volver a abrir la app
  (o recargarla) para que el manifest nuevo aplique.
- En horizontal verá la cabecera compacta (volver, **Comer aquí / Para llevar**, nombre y aviso
  de borrador), la fila de filtros **Todos / categorías / Rápidos**, la cuadrícula de tarjetas a
  la izquierda y el panel de la orden fijo a la derecha.
- En vertical (teléfono) se ahorra espacio: se oculta la barra superior del comedor y los
  indicadores, así como el botón atrás y el título “Nuevo pedido”; primero aparece el campo
  **Nombre del cliente** y debajo **Comer aquí / Para llevar** lado a lado en una fila compacta,
  seguidos de las categorías y la cuadrícula de productos. El panel de la orden queda arriba con
  su altura habitual de respaldo. En modo adición se muestra el destino compacto en lugar del
  selector y el nombre.
- Cada tarjeta de producto muestra su foto completa (o el placeholder de iniciales) y el nombre
  debajo, sin precio; el precio y el total están en el panel derecho. Las filas de la cuadrícula
  miden el alto real de la tarjeta y la cuadrícula tiene scroll vertical interno.
- Desplace solo la cuadrícula de productos y la lista de la orden; la página completa no debe
  hacer scroll. En teléfonos horizontales el pie del panel apila el resumen/empaque y el botón
  **Confirmar pedido** para que el total nunca se solape con el botón, incluso con montos largos.
  Si usa el teléfono en vertical, se mantiene el diseño de respaldo con el panel de orden arriba.

---

## 5. Administración con PIN

En Inicio, enlace **Administración**.

- El PIN inicial se define al instalar el servicio; en desarrollo es `2468` (solo desarrollo).
- El PIN se guarda con PBKDF2 (sal + SHA-256), nunca en claro.
- Tras 5 intentos fallidos, la administración bloquea nuevos intentos durante 5 minutos.
- La sesión dura 30 minutos y se cierra al tocar **Salir** o al expirar.
- Secciones:
  - **Productos:** tabla editable y compacta con buscador por nombre (sin distinguir mayúsculas
    ni acentos) y contador de visibles/total; la ruta Administración usa un contenedor más ancho
    en laptop y la tabla tiene scroll horizontal propio en ventanas angostas. Cada fila permite editar
    nombre, categoría, unidad, precio, **opciones de preparación** (separadas por coma, máximo
    12 opciones de 40 caracteres cada una), orden y activo/inactivo, y guardar con **Guardar**.
    La imagen (JPG, PNG o WebP, máximo 2 MB) se sube o reemplaza con **Cambiar/Subir** y se
    quita con **Quitar**; si falta o falla se muestra el placeholder de iniciales. Las filas
    inactivas (por ejemplo, Empaque) se ven atenuadas pero siguen editables para reactivarlas.
    La franja **Nuevo producto** solo pide nombre, categoría, precio, unidad e imagen opcional:
    crea el producto con `Activo = true`, `Orden = 999` y sin opciones; luego se editan en la
    tabla. Si el producto tiene opciones, el pedido exige elegir una. Un producto nunca se
    elimina físicamente.
  - **Categorías:** crear, editar, activar/desactivar o eliminar si no tiene productos.
  - **Platos rápidos:** crear/editar plantillas con productos y cantidades; activar/desactivar.
  - **Créditos:** crear y editar clientes autorizados (nombre, nota, activo/inactivo). Solo los
    clientes activos pueden recibir comandas a crédito; nunca se eliminan si tienen historial.
  - **Servidor:** versión, tiempo en línea, tamaño de la base, cola, salud de la impresora,
    último respaldo, totales del día; botones de respaldo inmediato, actualización y prueba de
    impresión (ticket protegido por PIN).

El PIN `PinInicial` de configuración **solo se usa cuando la base no tiene PIN**. Si ya existe
un PIN, cambiarlo requiere una tarea administrativa fuera de esta versión; conserve el PIN.

---

## 6. Respaldos y restauración

El servicio respalda automáticamente todos los días a las 00:30 (hora local) en
`C:\ProgramData\Comedor\backups`, conserva 14 archivos y verifica la integridad con SQLite.
También se puede forzar un respaldo desde Administración > Servidor o con:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\respaldar.ps1
```

Se pedirá el PIN. En HTTPS, la CA debe estar instalada en Windows; si hay problemas de
certificado, use `-Url http://127.0.0.1:5080` desde la propia laptop.

Para actualizar una instalación existente desde el repositorio sin tocar certificados:
`git pull --ff-only origin main` en la carpeta del repo del servidor y luego
`scripts\publicar-y-reiniciar.ps1` como administrador (respalda la BD, publica, reinicia y
verifica salud). Las migraciones pendientes se aplican solas al arrancar.

Para reemplazar intencionalmente la base de una instalación por el fixture completo de
pruebas (38 productos, 37 activos y Empaque inactivo; 209 comandas), use como administrador
`scripts\restaurar.ps1 -Archivo "...\tests\Comedor.Api.Tests\Fixtures\comedor-20261220.db" -Force`;
se guarda una copia previa en `backups\antes-restaurar-<fecha>` y se reemplazan los datos
actuales.

**Importante — fotos de productos:** los respaldos automáticos y `scripts\respaldar.ps1`
respaldan la base SQLite (`comedor.db`), **no** la carpeta de imágenes. Copie aparte
`C:\ProgramData\Comedor\media` (por ejemplo, a un USB o carpeta de red) con la misma frecuencia
que los respaldos de la base. Para respaldarla manualmente:

```powershell
$destino = "C:\ProgramData\Comedor\backups\media-$(Get-Date -Format yyyyMMdd-HHmmss)"
New-Item -ItemType Directory -Path $destino -Force
Copy-Item -Path "C:\ProgramData\Comedor\media\*" -Destination $destino -Recurse -Force
```

Si restaura la base en otro equipo o tras formatear, copie también la carpeta `media` para
recuperar las fotos; si faltan, los productos usarán el placeholder de iniciales.

### Restaurar

1. Detenga la operación del comedor.
2. Ejecute como administrador:

   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\restaurar.ps1 -Archivo "C:\ProgramData\Comedor\backups\comedor-AAAAMMDD-HHMMSS-fff.db"
   ```

3. Escriba `RESTAURAR` para confirmar.
4. El script detiene el servicio, guarda una copia de la base actual en
   `backups\antes-restaurar-...`, reemplaza la base, borra WAL/SHM antiguos, inicia el servicio
   y verifica `/api/salud`.
5. Abra la PWA, revise órdenes y totales del día antes de seguir.

Probarlo con una copia reciente es parte de la verificación manual. No copie el archivo
`comedor.db` mientras el servicio está en marcha: use el respaldo consistente.

---

## 7. Reinicios y trabajos pendientes

- Las comandas y los trabajos viven en SQLite; un reinicio no borra órdenes.
- Al iniciar, cualquier trabajo que quedó `EN_PROCESO` o `ENVIADO` sin resultado final pasa a
  `RESULTADO_INCIERTO`. Si el spooler confirma que sigue en cola sin empezar, se intenta
  cancelarlo; aun así el estado queda incierto para revisión humana.
- Esto evita reimprimir automáticamente algo que pudo haber salido.
- Si la impresora estaba apagada con trabajos en cola, al encenderla el spooler podría imprimir
  trabajos retenidos. **Revise cuántos tickets salieron antes de reimprimir.**

Reiniciar el servidor:

```powershell
Restart-Service ComedorApi
Get-Service ComedorApi
```

---

## 8. Instalación en Android

1. Conecte el Android a la misma red Wi-Fi del comedor.
2. Instale la CA local:
   - Transfiera `C:\ProgramData\Comedor\certs\ca-comedor.cer` al Android (USB, correo local,
     almacenamiento, etc.).
   - Ajustes > Seguridad > Cifrado y credenciales > Instalar un certificado > **Certificado de CA**.
   - Acepte la advertencia de seguridad. Android mostrará que la red puede ser supervisada.
3. Abra Chrome en `https://NOMBRE:5081` o `https://IP:5081`, según el nombre/IP que se haya
   incluido en el certificado. Si el nombre no resuelve, use la IP reservada; no dependa de
   `.local`/mDNS.
4. Menú de Chrome > **Agregar a pantalla de inicio**. La PWA debe abrir en modo independiente.
5. Verifique los indicadores de servidor e impresora y registre un pedido de prueba.

El certificado incluye SAN para el nombre, la IP, `localhost` y `127.0.0.1`. Si la IP de la
laptop cambia, configure una reserva DHCP o vuelva a generar el certificado con la IP nueva.

---

## 9. Instalación del servicio y firewall

Resumen (detalle en el README):

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publicar-produccion.ps1
powershell -ExecutionPolicy Bypass -File scripts\nuevo-certificado-local.ps1 -Nombre "comedor-laptop" -Ip 192.168.1.50
powershell -ExecutionPolicy Bypass -File scripts\instalar-servicio.ps1
```

- Servicio: `ComedorApi`, inicio automático, recuperación ante fallos.
- Cuenta por defecto: `LocalSystem`.
- Firewall: puerto HTTPS 5081, solo `LocalSubnet`.
- HTTP local 5080: solo para diagnóstico desde la laptop; no se abre en el firewall.
- Si la impresora está instalada solo para un usuario, `LocalSystem` no la verá. Instálela para
  todos los usuarios o use `-Cuenta` con la cuenta que la instaló. Esa cuenta debe tener el
  derecho **Iniciar sesión como servicio** (`secpol.msc` → Directivas de seguridad local →
  Directivas de seguridad → Asignación de derechos de usuario) y el script le dará permisos
  sobre datos y aplicación.
- Si se reinstala el servicio, quite el anterior con `scripts\instalar-servicio.ps1 -Quitar`.

---

## 10. Problemas frecuentes

| Síntoma | Qué revisar |
|---|---|
| La PWA dice “Sin conexión” | Wi-Fi del Android, IP/nombre de la laptop, servicio `ComedorApi`, firewall. |
| Error de certificado en Android | Instalar la CA correcta; usar el nombre/IP del SAN; no usar `https://localhost` desde el Android. |
| La impresora no aparece | Cable USB, encendido, driver, nombre exacto; ver `Get-Printer`. |
| Funciona en consola pero no como servicio | Impresora instalada solo para el usuario; instalar para todos o usar `-Cuenta`. |
| Sin papel / tapa abierta / atasco | Corregir y revisar el estado en la PWA; reimprimir manualmente si hace falta. |
| Comanda en `ERROR` | Revisar impresora y usar Reimprimir. |
| Comanda en `RESULTADO_INCIERTO` | Revisar tickets físicos y cola de Windows antes de reimprimir. |
| Se apagó la impresora con trabajos en cola | Al encender podría imprimir tarde; contar tickets antes de reimprimir. |
| El reporte no sale | Revisar la impresora y la cola; la solicitud se registra como trabajo de impresión. |
| La laptop se reinició | Iniciar sesión/servicio; revisar trabajos `RESULTADO_INCIERTO`. |
| No se puede entrar a Administración | PIN correcto; tras 5 fallos esperar 5 minutos; sesión de 30 minutos. |
| Una foto no aparece en el teléfono | La tarjeta muestra el placeholder de iniciales; verifique el archivo en Administración, recargue la PWA (la caché de `/media` dura hasta 30 días) o vuelva a subir la imagen. |
| La PWA no gira o sigue con diseño viejo | Cierre y vuelva a abrir la PWA o recargue en Chrome; verifique que el manifest actualizado tenga `orientation: any` y que el teléfono no tenga bloqueo de rotación activado. |
| No aparece el producto Empaque en el catálogo | Es correcto: quedó inactivo en Extras para conservar historial; el cargo automático de empaque para llevar sigue funcionando. |

Logs:

```powershell
Get-ChildItem C:\ProgramData\Comedor\logs
Get-Content (Get-ChildItem C:\ProgramData\Comedor\logs\*.log | Sort-Object LastWriteTime | Select-Object -Last 1).FullName -Tail 80
```

---

## 11. Verificación manual pendiente (para la persona)

Marque y anote resultados:

- [ ] Instalar la CA local en el Android real y abrir la PWA por HTTPS.
- [ ] Instalar la PWA en la pantalla de inicio del Android.
- [ ] Confirmar que el nombre local (DNS del router) y/o la IP reservada funcionan desde el Android.
- [ ] Registrar y **imprimir un pedido real desde la PWA**; verificar tildes, ñ, corte y total.
- [ ] Girar el Android entre horizontal y vertical y comprobar que la PWA sigue al sensor; en
      horizontal la cabecera es compacta, la cuadrícula muestra primero los populares con
      foto/placeholder y el panel de orden queda a la derecha con scroll interno; en vertical se
      usa el panel de orden superior de respaldo.
- [ ] Probar los filtros **Todos**, una categoría y **Rápidos**; agregar un plato rápido con un
      componente con preparación y cancelar para confirmar que no agrega componentes.
- [ ] Subir una foto desde Administración en la laptop, verla en la tarjeta del teléfono,
      reemplazarla, quitarla y confirmar que aparece el placeholder de iniciales.
- [ ] Verificar que **Empaque** no aparece en el catálogo y que un pedido `PARA LLEVAR` sigue
      cobrando automáticamente el empaque.
- [ ] Copiar `C:\ProgramData\Comedor\media` aparte y comprobar que las fotos se conservan.
- [ ] Elegir un producto con **opciones de preparación**, comprobar el modal táctil, que no abra
      el teclado y que la opción aparezca en la orden y bajo la línea del ticket de cocina.
- [ ] Intentar un **plato rápido con un componente que tenga opciones**, cancelar el modal y
      comprobar que no se agregó ningún componente del plato.
- [ ] Escenario **sin papel**: observar el estado y el mensaje; corregir y reimprimir manualmente.
- [ ] Escenario **tapa abierta**: observar el estado; cerrar y verificar.
- [ ] Escenario **USB desconectado**: observar el estado; reconectar.
- [ ] Escenario **impresora apagada antes de enviar**: observar el estado final; anotar si quedó
      en cola o se canceló.
- [ ] Escenario **impresora apagada a mitad de un trabajo**: revisar que no se declare
      `VERIFICADO` indebidamente y que no se reenvíe automáticamente.
- [ ] Escenario **apagada con trabajos en cola y luego encendida**: contar los tickets que
      salieron tarde y comprobar que **no se duplican** comandas por reenvíos del sistema.
- [ ] **Reiniciar la laptop con trabajos pendientes**: comprobar recuperación y estado
      `RESULTADO_INCIERTO` cuando corresponda.
- [ ] **Restaurar un respaldo** reciente y verificar órdenes/totales.
- [ ] **Un día completo de prueba** sin pérdida de comandas ni diferencias en totales.
- [ ] Verificar pagos, reimpresión con advertencia, búsqueda por número/nombre y reporte diario.
- [ ] Crear un cliente de crédito en Administración, cargar una comanda a crédito, registrar un
      abono parcial, liquidar el saldo y verificar que las comandas pasan a `PAGADA`; luego anular
      un abono con PIN y comprobar que el saldo y los estados se recalculan.
- [ ] Registrar gastos del día con y sin chips, comprobar el total, la lista y las tarjetas
      **Gastos del día** y **Neto (Ventas - Gastos)** en Ventas del día; anular uno con PIN y
      verificar que sigue visible como anulado, que deja de sumar y que el ticket del reporte
      muestra `GASTOS DEL DÍA`, `TOTAL GASTOS` y `NETO (VENTAS - GASTOS)` solo con gastos vigentes.

Anote fecha, persona y observaciones:

```text
Fecha: ____________________  Persona: ______________________________

Resultados:
______________________________________________________________________
______________________________________________________________________
______________________________________________________________________

Incidencias / pendientes:
______________________________________________________________________
______________________________________________________________________
```
