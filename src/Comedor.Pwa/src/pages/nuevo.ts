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
  etiquetaImpresion,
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
import { escapeHtml, mostrarCargando, toast } from '../ui';

type Etapa = 'menu' | 'revision' | 'enviando' | 'resultado';

interface EstadoNuevo {
  tipo: TipoPedido;
  nombreCliente: string;
  lineas: LineaCarrito[];
  observacionesGenerales: string;
  claveIdempotencia: string;
  etapa: Etapa;
  categorias: Categoria[];
  productos: Producto[];
  plantillas: Plantilla[];
  categoriaActiva: number | null;
  resultado: ComandaResumen | null;
  mensajeError: string;
  detalleError: string;
  inicioPoll: number;
  borradorRecuperado: boolean;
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
    etapa: 'menu',
    categorias: [],
    productos: [],
    plantillas: [],
    categoriaActiva: null,
    resultado: null,
    mensajeError: '',
    detalleError: '',
    inicioPoll: 0,
    borradorRecuperado: false,
  };

  const borradorInicial = leerBorrador();
  if (borradorInicial && borradorInicial.tipo === ruta.tipo
      && (borradorInicial.lineas.length > 0 || borradorInicial.nombreCliente.trim().length > 0)) {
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
    render();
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
    if (estado.nombreCliente.trim() || estado.lineas.length > 0 || estado.observacionesGenerales.trim()) {
      guardarBorrador(borradorActual());
    }
  }

  function render(): void {
    if (limpiado) {
      return;
    }

    if (estado.etapa === 'resultado') {
      renderResultado();
      return;
    }

    if (estado.etapa === 'revision' || estado.etapa === 'enviando') {
      renderRevision();
      return;
    }

    renderMenu();
  }

  function renderMenu(): void {
    const productosVisibles = estado.categoriaActiva === null
      ? estado.productos
      : estado.productos.filter((producto) => producto.categoriaId === estado.categoriaActiva);
    const total = calcularTotalCentavos(estado.lineas);
    const unidades = contarUnidades(estado.lineas);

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

    const productosHtml = productosVisibles.length === 0
      ? '<p class="texto-suave">No hay productos activos en esta categoría.</p>'
      : `<div class="cuadricula-productos">
           ${productosVisibles.map((producto) => `
             <button type="button" class="tarjeta-producto" data-producto="${producto.id}">
               <span class="producto-nombre">${escapeHtml(producto.nombre)}</span>
               <span class="producto-unidad">${escapeHtml(producto.unidad)}</span>
               <strong>${formatearCordobas(producto.precioCentavos)}</strong>
               <span class="producto-agregar" aria-hidden="true">+</span>
             </button>
           `).join('')}
         </div>`;

    contenedor.innerHTML = `
      <section class="pagina-pedido">
        <div class="barra-pagina">
          <a class="boton-volver" href="#/" aria-label="Volver al inicio">←</a>
          <div>
            <p class="etiqueta-superior">${escapeHtml(etiquetaTipo(estado.tipo))}</p>
            <h1>Nuevo pedido</h1>
          </div>
        </div>

        ${estado.borradorRecuperado
          ? `<div class="banner-borrador">
               <div><strong>Borrador recuperado</strong><p>Puede continuar donde lo dejó.</p></div>
               <button type="button" class="boton-texto" id="descartar-borrador">Descartar</button>
             </div>`
          : ''}

        ${estado.mensajeError
          ? `<div class="mensaje-error"><strong>${escapeHtml(estado.mensajeError)}</strong>${estado.detalleError ? `<p>${escapeHtml(estado.detalleError)}</p>` : ''}</div>`
          : ''}

        <label class="campo">
          <span>Nombre del cliente *</span>
          <input id="nombre-cliente" type="text" maxlength="80" autocomplete="off" placeholder="Nombre" value="${escapeHtml(estado.nombreCliente)}" />
        </label>

        ${plantillasHtml}

        <section class="bloque">
          <div class="titulo-bloque">
            <h2>Productos</h2>
            <small>Toque un producto para agregarlo</small>
          </div>
          <div class="fila-chips">${categoriasHtml}</div>
          ${productosHtml}
        </section>

        ${estado.lineas.length > 0
          ? `<div class="barra-carrito">
               <div>
                 <strong>${unidades} artículo(s)</strong>
                 <span>${formatearCordobas(total)}</span>
               </div>
               <button type="button" class="boton-primario" id="revisar">Ver pedido</button>
             </div>`
          : ''}
      </section>
    `;

    const entradaNombre = contenedor.querySelector<HTMLInputElement>('#nombre-cliente');
    entradaNombre?.addEventListener('input', () => {
      estado.nombreCliente = entradaNombre.value;
      guardarSiAplica();
    });

    contenedor.querySelector('#descartar-borrador')?.addEventListener('click', () => {
      borrarBorrador();
      estado.nombreCliente = '';
      estado.lineas = [];
      estado.observacionesGenerales = '';
      estado.claveIdempotencia = '';
      estado.borradorRecuperado = false;
      render();
      toast('Borrador descartado.');
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-categoria]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const valor = boton.dataset.categoria;
        estado.categoriaActiva = valor === 'todas' ? null : Number(valor);
        render();
      });
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-producto]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const producto = estado.productos.find((p) => p.id === Number(boton.dataset.producto));
        if (!producto) {
          return;
        }

        estado.lineas = agregarLinea(estado.lineas, {
          productoId: producto.id,
          nombre: producto.nombre,
          precioCentavos: producto.precioCentavos,
          cantidad: 1,
          observaciones: '',
        });
        guardarSiAplica();
        render();
        toast(`${producto.nombre} agregado.`);
      });
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-plantilla]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const plantilla = estado.plantillas.find((p) => p.id === Number(boton.dataset.plantilla));
        if (!plantilla) {
          return;
        }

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
        render();
        toast(`${plantilla.nombre} agregado.`);
      });
    });

    contenedor.querySelector('#revisar')?.addEventListener('click', () => {
      pasarARevision();
    });
  }

  function pasarARevision(): void {
    if (estado.lineas.length === 0) {
      toast('Agregue al menos un producto.', 'error');
      return;
    }

    const conClave = asegurarClave(borradorActual());
    estado.claveIdempotencia = conClave.claveIdempotencia;
    guardarBorrador(conClave);
    estado.mensajeError = '';
    estado.detalleError = '';
    estado.etapa = 'revision';
    render();
    window.scrollTo({ top: 0 });
  }

  function renderRevision(): void {
    const total = calcularTotalCentavos(estado.lineas);
    const enviando = estado.etapa === 'enviando';

    const lineasHtml = estado.lineas.map((linea, indice) => `
      <article class="linea-revision">
        <div class="linea-cabecera">
          <strong>${escapeHtml(linea.nombre)}</strong>
          <span>${formatearCordobas(linea.precioCentavos)} c/u</span>
        </div>
        <div class="linea-controles">
          <div class="control-cantidad">
            <button type="button" class="boton-cantidad" data-accion="menos" data-indice="${indice}" aria-label="Quitar uno">−</button>
            <span>${linea.cantidad}</span>
            <button type="button" class="boton-cantidad" data-accion="mas" data-indice="${indice}" aria-label="Agregar uno">+</button>
          </div>
          <strong>${formatearCordobas(calcularSubtotal(linea))}</strong>
          <button type="button" class="boton-texto" data-accion="quitar" data-indice="${indice}">Quitar</button>
        </div>
        <input
          type="text"
          class="entrada-observacion"
          maxlength="200"
          placeholder="Observación de esta línea (opcional)"
          value="${escapeHtml(linea.observaciones)}"
          data-obs="${indice}"
        />
      </article>
    `).join('');

    contenedor.innerHTML = `
      <section class="pagina-pedido">
        <div class="barra-pagina">
          <button type="button" class="boton-volver" id="volver-menu" aria-label="Volver">←</button>
          <div>
            <p class="etiqueta-superior">${escapeHtml(etiquetaTipo(estado.tipo))}</p>
            <h1>Revisar pedido</h1>
          </div>
        </div>

        ${estado.mensajeError
          ? `<div class="mensaje-error"><strong>${escapeHtml(estado.mensajeError)}</strong>${estado.detalleError ? `<p>${escapeHtml(estado.detalleError)}</p>` : ''}</div>`
          : ''}

        <label class="campo">
          <span>Nombre del cliente *</span>
          <input id="nombre-cliente" type="text" maxlength="80" autocomplete="off" placeholder="Nombre" value="${escapeHtml(estado.nombreCliente)}" />
        </label>

        <div class="lista-revision">${lineasHtml}</div>

        <label class="campo">
          <span>Observaciones generales</span>
          <textarea id="observaciones-generales" maxlength="300" rows="2" placeholder="Opcional">${escapeHtml(estado.observacionesGenerales)}</textarea>
        </label>

        <div class="resumen-total">
          <span>Total</span>
          <strong>${formatearCordobas(total)}</strong>
        </div>

        <button type="button" class="boton-primario boton-ancho" id="confirmar" ${enviando ? 'disabled' : ''}>
          ${enviando ? 'Enviando…' : 'Confirmar pedido'}
        </button>
        <p class="texto-suave pequeno centrado">El pedido se registrará antes de imprimirse. Una vez confirmado no se puede modificar ni cancelar.</p>
      </section>
    `;

    contenedor.querySelector('#volver-menu')?.addEventListener('click', () => {
      estado.etapa = 'menu';
      render();
    });

    const entradaNombre = contenedor.querySelector<HTMLInputElement>('#nombre-cliente');
    entradaNombre?.addEventListener('input', () => {
      estado.nombreCliente = entradaNombre.value;
      guardarSiAplica();
    });

    const observaciones = contenedor.querySelector<HTMLTextAreaElement>('#observaciones-generales');
    observaciones?.addEventListener('input', () => {
      estado.observacionesGenerales = observaciones.value;
      guardarSiAplica();
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-accion]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const indice = Number(boton.dataset.indice);
        const accion = boton.dataset.accion;
        if (accion === 'mas') {
          estado.lineas = cambiarCantidad(estado.lineas, indice, 1);
        } else if (accion === 'menos') {
          estado.lineas = cambiarCantidad(estado.lineas, indice, -1);
        } else if (accion === 'quitar') {
          estado.lineas = quitarLinea(estado.lineas, indice);
        }

        guardarSiAplica();

        if (estado.lineas.length === 0) {
          estado.etapa = 'menu';
          render();
          return;
        }

        render();
      });
    });

    contenedor.querySelectorAll<HTMLInputElement>('[data-obs]').forEach((entrada) => {
      entrada.addEventListener('change', () => {
        estado.lineas = actualizarObservacion(
          estado.lineas,
          Number(entrada.dataset.obs),
          entrada.value,
        );
        guardarSiAplica();
      });
    });

    contenedor.querySelector('#confirmar')?.addEventListener('click', () => {
      void confirmar();
    });
  }

  async function confirmar(): Promise<void> {
    if (estado.etapa === 'enviando') {
      return;
    }

    if (!estado.nombreCliente.trim()) {
      estado.mensajeError = 'El nombre del cliente es obligatorio.';
      estado.detalleError = '';
      estado.etapa = 'revision';
      render();
      return;
    }

    if (estado.lineas.length === 0) {
      estado.mensajeError = 'El pedido no tiene productos.';
      estado.etapa = 'revision';
      render();
      return;
    }

    const conClave = asegurarClave(borradorActual());
    estado.claveIdempotencia = conClave.claveIdempotencia;
    guardarBorrador(conClave);
    estado.mensajeError = '';
    estado.detalleError = '';
    estado.etapa = 'enviando';
    render();

    try {
      const resultado = await api.crearComanda(conClave, estado.claveIdempotencia);
      if (limpiado) {
        return;
      }

      borrarBorrador();
      estado.resultado = resultado;
      estado.etapa = 'resultado';
      estado.borradorRecuperado = false;
      render();
      iniciarPoll(resultado.id);

      if (resultado.reutilizada) {
        toast('La comanda ya estaba registrada; se recuperó sin duplicar.');
      }
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      estado.etapa = 'revision';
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

      render();
    }
  }

  function iniciarPoll(id: string): void {
    detenerPoll();
    estado.inicioPoll = Date.now();

    const consultar = async (): Promise<void> => {
      if (limpiado || estado.etapa !== 'resultado') {
        detenerPoll();
        return;
      }

      try {
        const detalle = await api.comanda(id);
        if (limpiado || estado.etapa !== 'resultado') {
          return;
        }

        estado.resultado = detalle.resumen;
        render();

        if (estadoImpresionFinal(detalle.resumen.estadoImpresion)
            || Date.now() - estado.inicioPoll > 60000) {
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
      estado.etapa = 'menu';
      render();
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
            <span class="badge ${resultado.estadoImpresion === 'VERIFICADO' ? 'estado-verificado' : resultado.estadoImpresion === 'ERROR' ? 'estado-error' : resultado.estadoImpresion === 'RESULTADO_INCIERTO' ? 'estado-incierto' : 'estado-proceso'}">
              ${escapeHtml(etiquetaImpresion(resultado.estadoImpresion))}
            </span>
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
      estado.etapa = 'menu';
      estado.borradorRecuperado = false;
      estado.mensajeError = '';
      estado.detalleError = '';
      render();
      window.scrollTo({ top: 0 });
    });

    contenedor.querySelector('#ver-ordenes')?.addEventListener('click', () => {
      navegar(`#/ordenes/${resultado.id}`);
    });
  }

  return limpiar;
}
