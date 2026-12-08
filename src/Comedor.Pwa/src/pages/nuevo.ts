import { api, ErrorApi } from '../api';
import {
  actualizarObservacion,
  agregarLinea,
  calcularSubtotal,
  calcularTotalCentavos,
  cambiarCantidad,
  contarUnidades,
  quitarLinea,
} from '../cart';
import {
  descripcionImpresion,
  estadoImpresionFinal,
  etiquetaTipo,
  formatearCordobas,
  formatearFechaHora,
} from '../format';
import {
  asegurarClave,
  borrarBorrador,
  guardarBorrador,
  leerBorrador,
} from '../idempotencia';
import type {
  Borrador,
  Categoria,
  ComandaResumen,
  LineaCarrito,
  Plantilla,
  Producto,
  TipoPedido,
} from '../models';
import { navegar, type Ruta } from '../router';
import { badgeImpresion, escapeHtml, mostrarCargando, toast } from '../ui';

interface EstadoNuevo {
  tipo: TipoPedido;
  nombreCliente: string;
  lineas: LineaCarrito[];
  observacionesGenerales: string;
  claveIdempotencia: string;
  categorias: Categoria[];
  productos: Producto[];
  plantillas: Plantilla[];
  categoriaActiva: number | null;
  resultado: ComandaResumen | null;
  mensajeError: string;
  detalleError: string;
  enviando: boolean;
  borradorRecuperado: boolean;
  inicioPoll: number;
}

export async function renderNuevo(
  contenedor: HTMLElement,
  ruta: Extract<Ruta, { nombre: 'nuevo' }>,
): Promise<() => void> {
  mostrarCargando(contenedor, 'Cargando catálogo…');
  document.title = `Pedido ${etiquetaTipo(ruta.tipo)} — Comedor`;

  const estado: EstadoNuevo = {
    tipo: ruta.tipo,
    nombreCliente: '',
    lineas: [],
    observacionesGenerales: '',
    claveIdempotencia: '',
    categorias: [],
    productos: [],
    plantillas: [],
    categoriaActiva: null,
    resultado: null,
    mensajeError: '',
    detalleError: '',
    enviando: false,
    borradorRecuperado: false,
    inicioPoll: 0,
  };

  const borradorInicial = leerBorrador();
  if (
    borradorInicial
    && borradorInicial.tipo === ruta.tipo
    && (borradorInicial.lineas.length > 0 || borradorInicial.nombreCliente.trim().length > 0)
  ) {
    estado.nombreCliente = borradorInicial.nombreCliente;
    estado.lineas = borradorInicial.lineas;
    estado.observacionesGenerales = borradorInicial.observacionesGenerales;
    estado.claveIdempotencia = borradorInicial.claveIdempotencia;
    estado.borradorRecuperado = true;
  }

  let limpiado = false;
  let temporizadorPoll: number | undefined;

  const detenerPoll = (): void => {
    if (temporizadorPoll !== undefined) {
      window.clearInterval(temporizadorPoll);
      temporizadorPoll = undefined;
    }
  };

  const limpiar = (): void => {
    limpiado = true;
    detenerPoll();
  };

  try {
    const [categorias, productos, plantillas] = await Promise.all([
      api.categorias(),
      api.productos(),
      api.plantillas(),
    ]);

    if (limpiado) {
      return limpiar;
    }

    estado.categorias = categorias;
    estado.productos = productos;
    estado.plantillas = plantillas;
    renderFormulario();
  } catch (excepcion) {
    if (limpiado) {
      return limpiar;
    }

    const mensaje = excepcion instanceof ErrorApi
      ? excepcion.message
      : 'No se pudo cargar el catálogo.';
    contenedor.innerHTML = `
      <div class="mensaje-error">
        <strong>${escapeHtml(mensaje)}</strong>
        <p>Revise la conexión con la laptop del comedor.</p>
        <button type="button" class="boton-primario" id="reintentar">Reintentar</button>
      </div>
    `;
    contenedor.querySelector('#reintentar')?.addEventListener('click', () => {
      void renderNuevo(contenedor, ruta);
    });

    return limpiar;
  }

  function elemento<T extends Element>(selector: string): T | null {
    return contenedor.querySelector<T>(selector);
  }

  function borradorActual(): Borrador {
    return {
      tipo: estado.tipo,
      nombreCliente: estado.nombreCliente.trim(),
      lineas: estado.lineas,
      observacionesGenerales: estado.observacionesGenerales,
      claveIdempotencia: estado.claveIdempotencia,
      actualizadoEn: new Date().toISOString(),
    };
  }

  function guardarSiAplica(): void {
    if (
      estado.nombreCliente.trim()
      || estado.lineas.length > 0
      || estado.observacionesGenerales.trim()
    ) {
      guardarBorrador(borradorActual());
    }
  }

  function renderFormulario(): void {
    const categoriasHtml = [
      `<button type="button" class="chip ${estado.categoriaActiva === null ? 'chip-activo' : ''}" data-categoria="todas">Todas</button>`,
      ...estado.categorias.map(
        (categoria) => `<button type="button" class="chip ${estado.categoriaActiva === categoria.id ? 'chip-activo' : ''}" data-categoria="${categoria.id}">${escapeHtml(categoria.nombre)}</button>`,
      ),
    ].join('');

    const plantillasHtml = estado.plantillas.length === 0
      ? ''
      : `<section class="bloque">
           <div class="titulo-bloque">
             <h2>Platos rápidos</h2>
             <small>Se agregan como productos individuales</small>
           </div>
           <div class="lista-plantillas">
             ${estado.plantillas.map((plantilla) => `
               <button type="button" class="tarjeta-plantilla" data-plantilla="${plantilla.id}">
                 <strong>${escapeHtml(plantilla.nombre)}</strong>
                 <span>${escapeHtml(plantilla.componentes.map((c) => `${c.cantidad} × ${c.nombreProducto}`).join(' · '))}</span>
                 <b>${formatearCordobas(plantilla.precioTotalCentavos)}</b>
               </button>
             `).join('')}
           </div>
         </section>`;

    contenedor.innerHTML = `
      <section class="pagina-pedido pedido-unificado">
        <div class="barra-pagina">
          <a class="boton-volver" href="#/" aria-label="Volver al inicio">←</a>
          <div>
            <p class="etiqueta-superior">${escapeHtml(etiquetaTipo(estado.tipo))}</p>
            <h1>Nuevo pedido</h1>
          </div>
        </div>

        ${estado.borradorRecuperado
          ? `<div class="banner-borrador" id="banner-borrador">
               <div><strong>Borrador recuperado</strong><p>Puede continuar donde lo dejó.</p></div>
               <button type="button" class="boton-texto" id="descartar-borrador">Descartar</button>
             </div>`
          : ''}

        <div class="pedido-grid">
          <div class="pedido-columna-catalogo">
            <label class="campo">
              <span>Nombre del cliente *</span>
              <input id="nombre-cliente" type="text" maxlength="80" autocomplete="off" placeholder="Nombre" value="${escapeHtml(estado.nombreCliente)}" />
            </label>

            ${plantillasHtml}

            <section class="bloque">
              <div class="titulo-bloque">
                <h2>Productos</h2>
                <small>Toque una fila para agregar</small>
              </div>
              <div class="fila-chips" id="chips-categorias">${categoriasHtml}</div>
              <div class="lista-productos-pedido" id="lista-productos-pedido"></div>
            </section>
          </div>

          <aside class="pedido-columna-orden" id="seccion-orden" aria-label="Orden actual">
            <div class="orden-encabezado">
              <div>
                <p class="etiqueta-superior">Orden actual</p>
                <h2>Tu pedido</h2>
              </div>
              <span class="contador-orden" id="orden-contador">0</span>
            </div>
            <p class="orden-cliente" id="orden-cliente">Cliente: falta el nombre</p>

            <div class="orden-vacia" id="orden-vacia">
              <strong>La orden está vacía</strong>
              <p>Toque los productos de la lista para agregarlos aquí.</p>
            </div>

            <div class="orden-campos" id="orden-campos" hidden>
              <div class="lista-revision" id="orden-lineas"></div>

              <label class="campo">
                <span>Observaciones generales</span>
                <textarea id="observaciones-generales" maxlength="300" rows="2" placeholder="Opcional">${escapeHtml(estado.observacionesGenerales)}</textarea>
              </label>

              <div class="resumen-total">
                <span>Total</span>
                <strong id="orden-total">${formatearCordobas(0)}</strong>
              </div>

              <div class="mensaje-error" id="mensaje-pedido" hidden></div>

              <button type="button" class="boton-primario boton-ancho" id="confirmar-pedido">
                Confirmar pedido
              </button>
              <p class="texto-suave pequeno centrado">
                El pedido se registra antes de imprimirse. Una vez confirmado no se puede modificar ni cancelar.
              </p>
            </div>
          </aside>
        </div>

        <div class="barra-carrito barra-carrito-movil" id="barra-carrito-movil" hidden>
          <div>
            <strong id="resumen-movil-texto">0 artículos</strong>
            <span id="resumen-movil-total"></span>
          </div>
          <button type="button" class="boton-primario" id="ir-a-orden">Ver orden</button>
        </div>
      </section>
    `;

    const nombre = elemento<HTMLInputElement>('#nombre-cliente');
    nombre?.addEventListener('input', () => {
      estado.nombreCliente = nombre.value;
      actualizarClienteOrden();
      guardarSiAplica();
    });

    const observaciones = elemento<HTMLTextAreaElement>('#observaciones-generales');
    observaciones?.addEventListener('input', () => {
      estado.observacionesGenerales = observaciones.value;
      guardarSiAplica();
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-categoria]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const valor = boton.dataset.categoria;
        estado.categoriaActiva = valor === 'todas' ? null : Number(valor);
        actualizarChips();
        renderProductos();
      });
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-plantilla]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const plantilla = estado.plantillas.find((p) => p.id === Number(boton.dataset.plantilla));
        if (plantilla) {
          agregarPlantilla(plantilla);
        }
      });
    });

    elemento('#ir-a-orden')?.addEventListener('click', () => {
      elemento<HTMLElement>('#seccion-orden')?.scrollIntoView({ behavior: 'smooth', block: 'start' });
    });

    elemento('#confirmar-pedido')?.addEventListener('click', () => {
      void confirmar();
    });

    elemento('#descartar-borrador')?.addEventListener('click', () => {
      descartarBorrador();
    });

    renderProductos();
    actualizarTodo();
  }

  function actualizarChips(): void {
    contenedor.querySelectorAll<HTMLButtonElement>('[data-categoria]').forEach((boton) => {
      const valor = boton.dataset.categoria;
      const activa = valor === 'todas'
        ? estado.categoriaActiva === null
        : estado.categoriaActiva === Number(valor);
      boton.classList.toggle('chip-activo', activa);
    });
  }

  function renderProductos(): void {
    const lista = elemento<HTMLElement>('#lista-productos-pedido');
    if (!lista) {
      return;
    }

    const visibles = estado.categoriaActiva === null
      ? estado.productos
      : estado.productos.filter((producto) => producto.categoriaId === estado.categoriaActiva);

    if (visibles.length === 0) {
      lista.innerHTML = '<p class="texto-suave">No hay productos activos en esta categoría.</p>';
      return;
    }

    lista.innerHTML = visibles.map((producto) => `
      <button type="button" class="producto-fila" data-producto="${producto.id}" aria-label="Agregar ${escapeHtml(producto.nombre)}">
        <span class="producto-fila-info">
          <strong>${escapeHtml(producto.nombre)}</strong>
          <small>${escapeHtml(producto.unidad)}</small>
        </span>
        <span class="producto-fila-precio">${formatearCordobas(producto.precioCentavos)}</span>
        <span class="producto-fila-cantidad" data-cantidad-producto="${producto.id}" aria-live="polite"></span>
        <span class="producto-fila-agregar" aria-hidden="true">+</span>
      </button>
    `).join('');

    lista.querySelectorAll<HTMLButtonElement>('[data-producto]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const producto = estado.productos.find((p) => p.id === Number(boton.dataset.producto));
        if (producto) {
          agregarProducto(producto);
        }
      });
    });

    actualizarCantidadesProductos();
  }

  function agregarProducto(producto: Producto): void {
    estado.lineas = agregarLinea(estado.lineas, {
      productoId: producto.id,
      nombre: producto.nombre,
      precioCentavos: producto.precioCentavos,
      cantidad: 1,
      observaciones: '',
    });
    guardarSiAplica();
    actualizarTodo();
  }

  function agregarPlantilla(plantilla: Plantilla): void {
    for (const componente of plantilla.componentes) {
      const producto = estado.productos.find((p) => p.id === componente.productoId);
      if (!producto) {
        continue;
      }

      estado.lineas = agregarLinea(estado.lineas, {
        productoId: producto.id,
        nombre: producto.nombre,
        precioCentavos: producto.precioCentavos,
        cantidad: componente.cantidad,
        observaciones: '',
      });
    }

    guardarSiAplica();
    actualizarTodo();
  }

  function actualizarTodo(): void {
    actualizarCantidadesProductos();
    actualizarClienteOrden();
    actualizarOrden();
    actualizarResumenMovil();
  }

  function actualizarCantidadesProductos(): void {
    const cantidades = new Map<number, number>();
    for (const linea of estado.lineas) {
      cantidades.set(linea.productoId, (cantidades.get(linea.productoId) ?? 0) + linea.cantidad);
    }

    contenedor.querySelectorAll<HTMLElement>('[data-cantidad-producto]').forEach((insignia) => {
      const cantidad = cantidades.get(Number(insignia.dataset.cantidadProducto)) ?? 0;
      insignia.textContent = cantidad > 0 ? String(cantidad) : '';
      insignia.classList.toggle('producto-fila-cantidad-visible', cantidad > 0);
    });
  }

  function actualizarClienteOrden(): void {
    const cliente = elemento<HTMLElement>('#orden-cliente');
    if (!cliente) {
      return;
    }

    const nombre = estado.nombreCliente.trim();
    cliente.textContent = `Cliente: ${nombre || 'falta el nombre'}`;
    cliente.classList.toggle('texto-error', !nombre);
  }

  function actualizarOrden(): void {
    const vacia = elemento<HTMLElement>('#orden-vacia');
    const campos = elemento<HTMLElement>('#orden-campos');
    const lineasContenedor = elemento<HTMLElement>('#orden-lineas');
    const contador = elemento<HTMLElement>('#orden-contador');
    const total = elemento<HTMLElement>('#orden-total');
    const boton = elemento<HTMLButtonElement>('#confirmar-pedido');

    if (!vacia || !campos || !lineasContenedor) {
      return;
    }

    const hayLineas = estado.lineas.length > 0;
    vacia.hidden = hayLineas;
    campos.hidden = !hayLineas;

    if (contador) {
      contador.textContent = String(contarUnidades(estado.lineas));
    }

    if (hayLineas) {
      lineasContenedor.innerHTML = estado.lineas.map((linea, indice) => `
        <article class="linea-revision">
          <div class="linea-cabecera">
            <strong>${escapeHtml(linea.nombre)}</strong>
            <span>${formatearCordobas(linea.precioCentavos)} c/u</span>
          </div>
          <div class="linea-controles">
            <div class="control-cantidad">
              <button type="button" class="boton-cantidad" data-orden-accion="menos" data-indice="${indice}" aria-label="Quitar uno">−</button>
              <span>${linea.cantidad}</span>
              <button type="button" class="boton-cantidad" data-orden-accion="mas" data-indice="${indice}" aria-label="Agregar uno">+</button>
            </div>
            <strong>${formatearCordobas(calcularSubtotal(linea))}</strong>
            <button type="button" class="boton-texto" data-orden-accion="quitar" data-indice="${indice}">Quitar</button>
          </div>
          <input
            type="text"
            class="entrada-observacion"
            maxlength="200"
            placeholder="Observación de esta línea (opcional)"
            value="${escapeHtml(linea.observaciones)}"
            data-orden-obs="${indice}"
          />
        </article>
      `).join('');

      lineasContenedor.querySelectorAll<HTMLButtonElement>('[data-orden-accion]').forEach((control) => {
        control.addEventListener('click', () => {
          const indice = Number(control.dataset.indice);
          const accion = control.dataset.ordenAccion;
          if (accion === 'mas') {
            estado.lineas = cambiarCantidad(estado.lineas, indice, 1);
          } else if (accion === 'menos') {
            estado.lineas = cambiarCantidad(estado.lineas, indice, -1);
          } else if (accion === 'quitar') {
            estado.lineas = quitarLinea(estado.lineas, indice);
          }

          guardarSiAplica();
          actualizarTodo();
        });
      });

      lineasContenedor.querySelectorAll<HTMLInputElement>('[data-orden-obs]').forEach((entrada) => {
        entrada.addEventListener('input', () => {
          estado.lineas = actualizarObservacion(
            estado.lineas,
            Number(entrada.dataset.ordenObs),
            entrada.value,
          );
          guardarSiAplica();
        });
      });
    } else {
      lineasContenedor.innerHTML = '';
    }

    if (total) {
      total.textContent = formatearCordobas(calcularTotalCentavos(estado.lineas));
    }

    if (boton) {
      boton.disabled = estado.enviando;
      boton.textContent = estado.enviando ? 'Enviando…' : 'Confirmar pedido';
    }

    actualizarMensajeError();
  }

  function actualizarResumenMovil(): void {
    const barra = elemento<HTMLElement>('#barra-carrito-movil');
    const texto = elemento<HTMLElement>('#resumen-movil-texto');
    const total = elemento<HTMLElement>('#resumen-movil-total');
    if (!barra || !texto || !total) {
      return;
    }

    const hayLineas = estado.lineas.length > 0;
    barra.hidden = !hayLineas;
    if (!hayLineas) {
      return;
    }

    const unidades = contarUnidades(estado.lineas);
    texto.textContent = `${unidades} artículo${unidades === 1 ? '' : 's'}`;
    total.textContent = formatearCordobas(calcularTotalCentavos(estado.lineas));
  }

  function actualizarMensajeError(): void {
    const caja = elemento<HTMLElement>('#mensaje-pedido');
    if (!caja) {
      return;
    }

    if (!estado.mensajeError) {
      caja.hidden = true;
      caja.innerHTML = '';
      return;
    }

    caja.hidden = false;
    caja.innerHTML = `
      <strong>${escapeHtml(estado.mensajeError)}</strong>
      ${estado.detalleError ? `<p>${escapeHtml(estado.detalleError)}</p>` : ''}
    `;
  }

  function descartarBorrador(): void {
    borrarBorrador();
    estado.nombreCliente = '';
    estado.lineas = [];
    estado.observacionesGenerales = '';
    estado.claveIdempotencia = '';
    estado.borradorRecuperado = false;
    estado.mensajeError = '';
    estado.detalleError = '';

    const nombre = elemento<HTMLInputElement>('#nombre-cliente');
    if (nombre) {
      nombre.value = '';
    }

    const observaciones = elemento<HTMLTextAreaElement>('#observaciones-generales');
    if (observaciones) {
      observaciones.value = '';
    }

    elemento<HTMLElement>('#banner-borrador')?.remove();
    actualizarTodo();
    toast('Borrador descartado.');
  }

  async function confirmar(): Promise<void> {
    if (estado.enviando) {
      return;
    }

    if (estado.lineas.length === 0) {
      estado.mensajeError = 'La orden está vacía.';
      estado.detalleError = 'Agregue al menos un producto de la lista.';
      actualizarMensajeError();
      return;
    }

    if (!estado.nombreCliente.trim()) {
      estado.mensajeError = 'El nombre del cliente es obligatorio.';
      estado.detalleError = 'Escriba el nombre antes de confirmar.';
      actualizarMensajeError();
      toast('Escriba el nombre del cliente.', 'error');
      const nombre = elemento<HTMLInputElement>('#nombre-cliente');
      nombre?.focus();
      nombre?.scrollIntoView({ behavior: 'smooth', block: 'center' });
      return;
    }

    estado.mensajeError = '';
    estado.detalleError = '';
    actualizarMensajeError();

    const conClave = asegurarClave(borradorActual());
    estado.claveIdempotencia = conClave.claveIdempotencia;
    guardarBorrador(conClave);

    estado.enviando = true;
    actualizarOrden();

    try {
      const resultado = await api.crearComanda(conClave, estado.claveIdempotencia);
      if (limpiado) {
        return;
      }

      borrarBorrador();
      estado.resultado = resultado;
      estado.enviando = false;
      estado.borradorRecuperado = false;
      renderResultado();
      iniciarPoll(resultado.id);

      if (resultado.reutilizada) {
        toast('La comanda ya estaba registrada; se recuperó sin duplicar.');
      }
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      estado.enviando = false;
      if (excepcion instanceof ErrorApi) {
        estado.mensajeError = excepcion.message;
        estado.detalleError = excepcion.detalle ?? '';
        if (excepcion.estado === 409) {
          estado.detalleError =
            'La clave de este borrador ya fue usada con otros datos. Revise las órdenes registradas antes de crear otra comanda.';
        }
      } else {
        estado.mensajeError = 'No se pudo confirmar el pedido.';
        estado.detalleError = 'Intente de nuevo; se usará la misma clave para evitar duplicados.';
      }

      actualizarOrden();
      toast(estado.mensajeError, 'error');
    }
  }

  function iniciarPoll(id: string): void {
    detenerPoll();
    estado.inicioPoll = Date.now();

    const consultar = async (): Promise<void> => {
      if (limpiado || !estado.resultado) {
        detenerPoll();
        return;
      }

      try {
        const detalle = await api.comanda(id);
        if (limpiado || !estado.resultado) {
          return;
        }

        estado.resultado = detalle.resumen;
        renderResultado();

        if (
          estadoImpresionFinal(detalle.resumen.estadoImpresion)
          || Date.now() - estado.inicioPoll > 60000
        ) {
          detenerPoll();
        }
      } catch {
        if (Date.now() - estado.inicioPoll > 60000) {
          detenerPoll();
        }
      }
    };

    temporizadorPoll = window.setInterval(() => {
      void consultar();
    }, 2000);
    void consultar();
  }

  function renderResultado(): void {
    const resultado = estado.resultado;
    if (!resultado) {
      renderFormulario();
      return;
    }

    const final = estadoImpresionFinal(resultado.estadoImpresion);
    contenedor.innerHTML = `
      <section class="pagina-resultado">
        <p class="etiqueta-superior">${escapeHtml(etiquetaTipo(resultado.tipoPedido))}</p>
        <h1>Comanda ${String(resultado.numeroDiario).padStart(3, '0')}</h1>
        <p class="texto-suave">${escapeHtml(resultado.nombreCliente)} · ${formatearCordobas(resultado.totalCentavos)}</p>
        <p class="texto-suave pequeno">${formatearFechaHora(resultado.fechaCreacion)}</p>

        ${resultado.reutilizada
          ? `<div class="aviso">Esta comanda ya estaba registrada. No se creó una nueva ni se envió otro trabajo.</div>`
          : ''}

        <div class="tarjeta-impresion">
          <div class="fila-estado">
            <span>Estado de impresión</span>
            ${badgeImpresion(resultado.estadoImpresion)}
          </div>
          <p>${escapeHtml(descripcionImpresion(resultado.estadoImpresion))}</p>
          ${final ? '' : '<p class="texto-suave pequeno">Actualizando el estado automáticamente…</p>'}
        </div>

        <div class="acciones-resultado">
          <button type="button" class="boton-primario" id="nuevo-pedido">Nuevo pedido</button>
          <button type="button" class="boton-secundario" id="ver-ordenes">Ver órdenes</button>
        </div>
      </section>
    `;

    contenedor.querySelector('#nuevo-pedido')?.addEventListener('click', () => {
      detenerPoll();
      estado.nombreCliente = '';
      estado.lineas = [];
      estado.observacionesGenerales = '';
      estado.claveIdempotencia = '';
      estado.resultado = null;
      estado.enviando = false;
      estado.borradorRecuperado = false;
      estado.mensajeError = '';
      estado.detalleError = '';
      renderFormulario();
      window.scrollTo({ top: 0 });
    });

    contenedor.querySelector('#ver-ordenes')?.addEventListener('click', () => {
      navegar(`#/ordenes/${resultado.id}`);
    });
  }

  return limpiar;
}
