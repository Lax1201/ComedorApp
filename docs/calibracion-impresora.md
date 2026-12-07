# Calibración física de la impresora AON PR-200

**Fase 1 — mecanismo de impresión (backend → AON PR-200 por USB)**

Este documento es una lista de verificación para la persona que tiene la impresora a la mano.
No requiere conocimientos de programación: solo ejecutar comandos y anotar lo que ocurre.

Datos ya confirmados del hardware: papel térmico de **80 mm**, interfaz **USB** (mini-USB,
dispositivo), fuente **ANK 12×24**. Todo lo demás (soporte ESC/POS, code page para tildes y ñ,
columnas, comando de corte, si Windows la expone como impresora USB o como COM, y si hay
comunicación bidireccional) se confirma o corrige con esta prueba.

> **Importante:** no se debe asumir ningún valor. Los valores iniciales del sistema son
> supuestos: `Columns = 48`, `EscTId = 19`, `EncodingName = ibm858`, corte `1D 56 42 03`,
> 4 líneas de avance. Esta guía sirve para confirmarlos o cambiarlos.

---

## Antes de empezar

1. Confirme que la laptop es Windows y que tiene el SDK de .NET 10:

   ```powershell
   dotnet --version
   ```

   Debe empezar con `10.`.

2. Conecte la impresora por USB, enciéndala y ponga un rollo de papel de 80 mm.

3. Abra PowerShell **en la carpeta del repositorio** (`ComedorApp`), donde está
   `ComedorApp.sln`. Todos los comandos de esta guía se ejecutan desde ahí.

4. La configuración vive en `src/Comedor.Api/appsettings.json`, sección `Printing`.
   El proyecto de consola lee automáticamente ese archivo. Si cambia un valor, vuelva a
   ejecutar el comando; no hace falta recompilar.

5. Si la impresora tiene otro nombre en Windows, puede sobreescribirlo en cada comando con
   `--impresora "NOMBRE EXACTO"` sin editar el archivo. Ejemplo:

   ```powershell
   dotnet run --project src/Comedor.PrintSpike -- texto --impresora "AON PR-200"
   ```

6. Si algo falla, el programa muestra un mensaje en español y una sugerencia. Anótelo en la
   sección 11.

---

## 1. Cómo aparece la PR-200 en Windows

Ejecute:

```powershell
dotnet run --project src/Comedor.PrintSpike -- listar
```

Anote:

- [ ] La PR-200 aparece en la lista: **sí / no**
- Nombre exacto en Windows: `________________________________________________`
- Puerto (por ejemplo `USB001`, `USB002`, `COM3`, `WSD-...`): `____________________`
- Driver instalado: `__________________________________________________________`
- Estado que muestra el listado (Ok/Offline/…): `______________________________`
- ¿Cómo se instaló? (CD del fabricante, Windows Update, driver descargado, "Agregar
  impresora", otro): `_____________________________________________________________`
- ¿Se instaló para **todos los usuarios** o solo para su usuario?
  **todos / solo mi usuario / no sé**

Notas:

- Si aparece como `USB00x`, el camino esperado es el spooler RAW de Windows.
- Si aparece como `COMx`, habrá que evaluar un transporte serie en la Fase 2. Anótelo.
- Si **no aparece**, revise el cable, el puerto y el driver antes de seguir. No invente un
  nombre.

---

## 2. Prueba `texto`

Con la impresora encendida:

```powershell
dotnet run --project src/Comedor.PrintSpike -- texto
```

Anote:

- [ ] Imprimió: **sí / no**
- [ ] El ticket salió completo y legible: **sí / no**
- Id de trabajo del spooler que mostró la consola: `__________________________`
- Resultado del monitor que mostró la consola: `_____________________________`
- Si falló, mensaje exacto: `______________________________________________`

---

## 3. Prueba `acentos`: code page para tildes y ñ

```powershell
dotnet run --project src/Comedor.PrintSpike -- acentos
```

El ticket imprime varias líneas, cada una con un número de `ESC t` y el texto
`áéíóúñÑ¿¡üÜ`. Anote qué líneas se ven **correctas** (todas las letras con sus tildes/ñ,
sin símbolos raros):

| Línea (ESC t / codificación) | ¿Se ve correcta? | Observación |
|---|---|---|
| 0 / ibm437 | sí / no | |
| 2 / ibm850 | sí / no | |
| 3 / ibm860 | sí / no | |
| 4 / ibm863 | sí / no | |
| 5 / ibm865 | sí / no | |
| 16 / windows-1252 | sí / no | |
| 17 / ibm866 | sí / no | |
| 18 / ibm852 | sí / no | |
| 19 / ibm858 | sí / no | |
| 25 / windows-1257 | sí / no | |

Valor elegido:

- `CodePage.EscTId` = `______`
- `CodePage.EncodingName` = `____________________`

Si ninguna línea se ve bien, imprima el ticket y anote qué caracteres salen en lugar de
`áéíóúñÑ¿¡üÜ`. Puede probar otras combinaciones cambiando temporalmente el archivo
`appsettings.json` (sección `Printing.CodePage`). Si la impresora no soporta tildes, habrá
que decidir si se aceptan o se sustituyen; regístrelo en las observaciones.

---

## 4. Prueba `ancho`: columnas y ancho útil

```powershell
dotnet run --project src/Comedor.PrintSpike -- ancho
```

El ticket imprime una regla de `1234567890` repetidos y una línea de `=`. Anote:

- ¿Cuántos caracteres caben realmente en una línea sin que la impresora los parta o los
  amontone? `______`
- ¿El ancho útil del papel es de 80 mm completos o tiene márgenes?
  Ancho medido con regla: `______ mm`
- [ ] La línea de `=` configurada (48 caracteres) sale en una sola línea: **sí / no**
- Si no sale completa, ¿en qué carácter se parte? `______`
- `Columns` propuesto = `______` (el valor que quepa limpio; por defecto 48)

Sugerencia: si 48 no cabe, pruebe 42, 40, 32, etc. Cambie `Printing:Columns` en
`src/Comedor.Api/appsettings.json` y repita la prueba.

---

## 5. Prueba `corte`: comando y avance

```powershell
dotnet run --project src/Comedor.PrintSpike -- corte
```

El ticket prueba, en orden:

- **A)** `1D 56 01` (GS V 1)
- **B)** `1D 56 00` (GS V 0)
- **C)** el comando configurado (`1D 56 42 03` por defecto)

Anote qué hizo cada comando:

| Comando | ¿Cortó? | ¿Parcial o total? | ¿Cortó el texto? | Observación |
|---|---|---|---|---|
| A) `1D 56 01` | sí / no | parcial / total | sí / no | |
| B) `1D 56 00` | sí / no | parcial / total | sí / no | |
| C) configurado `______________` | sí / no | parcial / total | sí / no | |

- ¿Cuántas líneas de avance hacen falta para que el corte no corte texto?
  `______` (valor inicial: 4)
- Comando ganador y valor para `CutCommandHex`: `____________________________`
- ¿Hace falta habilitar/deshabilitar el corte? `EnableCut` = **true / false**

Si ningún comando corta, anote qué sale impreso al final (basura, nada, avance de papel) y
deje `EnableCut = false` para no arriesgar. El corte se puede ajustar en la Fase 2.

---

## 6. Ticket y reimpresión desde la consola

```powershell
dotnet run --project src/Comedor.PrintSpike -- ticket
dotnet run --project src/Comedor.PrintSpike -- reimpresion
```

Anote:

- [ ] `ticket` salió completo y legible: **sí / no**
- [ ] Las tildes y la ñ del ticket salieron bien: **sí / no**
- [ ] Se ve el número de comanda grande: **sí / no**
- [ ] Se ve `PARA AQUÍ`, el cliente `Peña`, los productos y `Obs: servir rápido`: **sí / no**
- [ ] Se ve `TOTAL C$ 120.00` (sin precios por línea): **sí / no**
- [ ] Se ve `COMANDA DE COCINA`: **sí / no**
- [ ] Cortó al final: **sí / no**
- [ ] `reimpresion` muestra `*** REIMPRESIÓN ***`: **sí / no**
- Resultado del monitor en cada comando: `_____________________________________`
- Ids de trabajo: `__________________________________________________________`

> El total `C$ 120.00` es un dato fijo de ejemplo para la prueba, no un precio real del
> comedor.

---

## 7. Prueba desde la API (HTTP)

En una terminal:

```powershell
dotnet run --project src/Comedor.Api
```

Debe mostrar que escucha en `http://0.0.0.0:5080`. Deje esa terminal abierta.

En otra terminal:

```powershell
Invoke-RestMethod http://127.0.0.1:5080/api/salud
Invoke-RestMethod http://127.0.0.1:5080/api/impresion/estado
Invoke-RestMethod http://127.0.0.1:5080/api/impresion/impresoras
```

Para enviar el ticket de prueba:

```powershell
$cuerpo = @{ tipo = "ticket" } | ConvertTo-Json
$enviado = Invoke-RestMethod -Method Post `
  -Uri http://127.0.0.1:5080/api/impresion/prueba `
  -ContentType "application/json" `
  -Body $cuerpo

$enviado
```

Debe responder `202` con `idPrueba`, `idTransporte` y `estado: "ENVIADO"`.

Espere unos segundos y consulte el estado final:

```powershell
Start-Sleep -Seconds 5
Invoke-RestMethod "http://127.0.0.1:5080/api/impresion/prueba/$($enviado.idPrueba)"
```

Anote:

- [ ] El ticket de la API imprimió: **sí / no**
- `idTransporte`: `__________________`
- Secuencia de estados observada (ENVIADO → …): `________________________________`
- Estado final: **VERIFICADO / ERROR / RESULTADO_INCIERTO**
- Mensaje y observaciones: `_____________________________________________________`
- ¿El estado final le parece coherente con lo que pasó en la impresora? **sí / no**

También pruebe un tipo inválido para ver la validación (debe dar `400`):

```powershell
try {
  Invoke-RestMethod -Method Post -Uri http://127.0.0.1:5080/api/impresion/prueba `
    -ContentType "application/json" -Body '{"tipo":"otro"}'
} catch {
  Write-Host $_.ErrorDetails.Message
}
```

---

## 8. Prueba como servicio de Windows

Abra PowerShell **como administrador** en la carpeta del repositorio.

Primero publique la API y la consola (esto puede tardar unos minutos):

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1
```

Luego registre, inicie y pruebe el servicio temporal:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\probar-como-servicio.ps1
```

El script:

1. Registra `ComedorApiPrueba` (cuenta `LocalSystem` por defecto).
2. Inicia el servicio.
3. Llama a `/api/salud`.
4. Envía un ticket de prueba y muestra el estado final.

Anote:

- [ ] Funcionó como servicio: **sí / no**
- [ ] El ticket salió desde el servicio: **sí / no**
- Estado final desde el servicio: **VERIFICADO / ERROR / RESULTADO_INCIERTO**
- Mensaje: `____________________________________________________________________`
- Si falló, ¿el script indicó que el servicio no ve la impresora? **sí / no**
- ¿La impresora estaba instalada solo para su usuario? **sí / no / no sé**

Si falla porque el servicio no ve la impresora, el script muestra qué hacer. Resumen:
instale la AON PR-200 **para todos los usuarios** (o ejecute el servicio con la cuenta del
usuario que la instaló, usando `-Cuenta`). Anote la solución que funcionó.

Al terminar, quite el servicio:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\probar-como-servicio.ps1 -Quitar
```

Compruebe que ya no existe:

```powershell
Get-Service ComedorApiPrueba -ErrorAction SilentlyContinue
```

---

## 9. Escenarios de error

Para cada escenario, haga **una prueba a la vez** y revise antes la cola de Windows:

```powershell
Get-Printer -Name "AON PR-200" | Format-List Name, PrinterStatus, JobCount
Get-PrintJob -PrinterName "AON PR-200"
```

Si quedó un trabajo atascado, puede verlo con `Get-PrintJob`. **No reenvíe** sin anotar el
resultado anterior: el objetivo es comprobar cómo clasifica el monitor, no llenar la cola.

### 9.1. Tapa abierta

1. Con la impresora encendida, abra la tapa.
2. Ejecute `estado` en una terminal:

   ```powershell
   dotnet run --project src/Comedor.PrintSpike -- estado
   ```

3. Sin cerrar la tapa, en otra terminal ejecute `ticket`.
4. Anote:

- Banderas crudas que mostró `estado` (impresora y último trabajo): `________________`
- Salud reportada: `________________`
- Estado final del monitor: **VERIFICADO / ERROR / RESULTADO_INCIERTO**
- ¿Era esperable? **sí / no**
- Notas: `__________________________________________________________________`

### 9.2. Sin papel

1. Retire el rollo o deje que el papel se termine (según el sensor de la PR-200).
2. Ejecute `estado` y luego `ticket`.
3. Anote:

- Banderas crudas de `estado`: `______________________________________________`
- Estado final del monitor: `_______________________________________________`
- ¿Salió algún ticket parcial? **sí / no**
- Notas: `__________________________________________________________________`

### 9.3. Impresora apagada antes de enviar

1. Apague la impresora (deje el USB conectado).
2. Ejecute `ticket`.
3. El monitor esperará hasta `JobTimeoutSeconds` (30 s por defecto). Anote:

- ¿La API/consola informó el id de trabajo del spooler? **sí / no** → `____________`
- Banderas/estado del spooler durante la espera (`estado` u observaciones): `________`
- Estado final del monitor: `_______________________________________________`
- ¿Se canceló el trabajo? **sí / no / no sé**
- ¿Quedó algo en la cola después? (`Get-PrintJob`) **sí / no**
- Notas: `__________________________________________________________________`

### 9.4. Impresora apagada a mitad de un trabajo

1. Ejecute `ticket` (o `ancho`, que es más largo).
2. Apenas empiece a imprimir, apague la impresora o abra la tapa.
3. Anote:

- Banderas/estado durante la impresión: `_____________________________________`
- Estado final del monitor: `_______________________________________________`
- ¿Salió un ticket parcial? **sí / no**
- ¿El monitor declaró VERIFICADO indebidamente? **sí / no**
- Notas: `__________________________________________________________________`

### 9.5. Cable USB desconectado

1. Desconecte el cable USB (con la impresora encendida o apagada, anótelo).
2. Ejecute `estado` y luego `ticket`.
3. Anote:

- Salud de la impresora: `__________________________________________________`
- Banderas crudas: `_________________________________________________________`
- Estado final del monitor: `_______________________________________________`
- Notas: `__________________________________________________________________`

### 9.6. Impresora apagada con trabajo en cola y luego encendida

1. Apague la impresora.
2. Ejecute `ticket`. Espere a que el monitor termine o a que la consola muestre el resultado.
3. **No envíe otro ticket todavía.**
4. Encienda la impresora y espere 30–60 segundos.
5. Anote:

- ¿El trabajo quedó en la cola al terminar el monitor? **sí / no**
- ¿Se canceló (desapareció) o siguió en cola? `________________________________`
- Al encender, ¿imprimió tarde? **sí / no**
- ¿Cuántos tickets salieron en total? `______`
- Estado final del monitor: `_______________________________________________`
- ¿Habría riesgo de duplicado si el sistema reimprimiera automáticamente? **sí / no**
- Notas: `__________________________________________________________________`

> Este escenario es el más importante para la doble cola. Si el spooler retiene el trabajo
> y la impresora lo imprime al encender, el sistema **no debe** haber reenviado nada.

### 9.7. Resumen de escenarios

| Escenario | Banderas del spooler | Estado final del monitor | ¿Coherente? | Notas |
|---|---|---|---|---|
| Tapa abierta | | | sí / no | |
| Sin papel | | | sí / no | |
| Apagada antes de enviar | | | sí / no | |
| Apagada a mitad | | | sí / no | |
| USB desconectado | | | sí / no | |
| Cola + encendido tardío | | | sí / no | |

---

## 10. Comunicación bidireccional

```powershell
dotnet run --project src/Comedor.PrintSpike -- bidireccional
```

Anote:

- [ ] Respondió `DLE EOT`: **sí / no**
- ¿Qué comando respondió? `_________________________________________________`
- Bytes de respuesta (hexadecimal): `________________________________________`
- ¿`ReadPrinter` funcionó? **sí / no**
- ¿Se quedó esperando o respondió rápido? `__________________________________`
- Conclusión: ¿se puede usar verificación ESC/POS bidireccional en la Fase 2?
  **sí / no / a evaluar**

Este sondeo crea un trabajo RAW en el spooler; no debería imprimir texto. Si sale basura,
anótelo y no lo repita.

---

## 11. Observaciones libres

- Problemas encontrados: `______________________________________________________`
- Diferencias entre lo esperado y lo observado: `________________________________`
- ¿La impresora hace algún ruido, avanza papel o corta de forma extraña?
  `____________________________________________________________________________`
- ¿El cable USB es el original? ¿Usa hub? `______________________________________`
- Fotos del ticket (si ayudan): adjúntelas fuera del repositorio o indique su ubicación:
  `____________________________________________________________________________`
- Cualquier otro dato útil para la Fase 2: `_____________________________________`

---

## Valores finales para `appsettings.json`

Copie estos valores a `src/Comedor.Api/appsettings.json`, sección `Printing`, y vuelva a
publicar si va a probar como servicio. Si deja un valor en blanco, use el que trae el
archivo actualmente.

```json
"Printing": {
  "Transport": "WindowsSpooler",
  "PrinterName": "AON PR-200",
  "Columns": 48,
  "CodePage": {
    "EscTId": 19,
    "EncodingName": "ibm858"
  },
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

Valores confirmados en esta calibración:

| Campo | Valor final | Confirmado con la impresora |
|---|---|---|
| `PrinterName` | | sí / no |
| `Columns` | | sí / no |
| `CodePage.EscTId` | | sí / no |
| `CodePage.EncodingName` | | sí / no |
| `EnableCut` | | sí / no |
| `CutCommandHex` | | sí / no |
| `FeedLinesBeforeCut` | | sí / no |

Notas sobre `Transport`: use `"WindowsSpooler"` si la PR-200 aparece como impresora USB en
Windows. Si la prueba demuestra que solo aparece como puerto COM o que el spooler no sirve,
**no cambie el transporte todavía**: anótelo y será una decisión de la Fase 2 (transporte
serie o WinUSB).

**Cuando termine, devuelva este documento lleno.** Con esos datos se ajusta la configuración
y se cierra la Fase 1.
