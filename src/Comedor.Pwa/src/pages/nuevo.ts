import { api, ErrorApi } from '../api';
import {
  agregarLinea,
  calcularTotalCentavos,
  cambiarCantidad,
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
  claveIdempotencia: string;
  categorias: Categoria[];
  productos: Producto[];
  plantillas: Plantilla[];
  categoriaActiva: number | null;
  resultado: ComandaResumen | null;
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
    claveIdempotencia: '',
    categorias: [],
    productos: [],
    plantillas: [],
    categoriaActiva: null,
    resultado: null,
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
    estado.claveIdempotencia = borradorInicial.claveIdempotencia;
    estado.borradorRecuperado = true;
  }

  let limpiado = false;
  let temporizadorPoll: number | undefined;
  let cerrarModalActivo: (() => void) | null = null;

  const medirBarraSuperior = (): void => {
    const barra = document.querySelector<HTMLElement>('.barra-superior');
    if (!barra) {
      return;
    }

    const altura = Math.ceil(barra.getBoundingClientRect().height);
    if (altura > 0) {
      document.documentElement.style.setProperty('--alto-barra-superior', `${altura}px`);
    }
  };

  const detenerPoll = (): void => {
    if (temporizadorPoll !== undefined) {
      window.clearInterval(temporizadorPoll);
      temporizadorPoll = undefined;
    }
  };

  let observadorBarra: ResizeObserver | undefined;
  const barraSuperior = document.querySelector<HTMLElement>('.barra-superior');
  if (barraSuperior && typeof ResizeObserver !== 'undefined') {
    observadorBarra = new ResizeObserver(() => medirBarraSuperior());
    observadorBarra.observe(barraSuperior);
  }

  const limpiar = (): void => {
    limpiado = true;
    cerrarModalActivo?.();
    detenerPoll();
    window.removeEventListener('resize', medirBarraSuperior);
    observadorBarra?.disconnect();
  };

  window.addEventListener('resize', medirBarraSuperior);
  medirBarraSuperior();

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
      observacionesGenerales: '',
      claveIdempotencia: estado.claveIdempotencia,
      actualizadoEn: new Date().toISOString(),
    };
  }

  function guardarSiAplica(): void {
    if (estado.nombreCliente.trim() || estado.lineas.length > 0) {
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
            <div class="lista-revision" id="orden-lineas"></div>
            <div class="orden-panel-pie">
              <span class="orden-panel-total">Total <strong id="orden-total">${formatearCordobas(0)}</strong></span>
              <button type="button" class="boton-primario" id="confirmar-pedido" disabled>
                Confirmar pedido
              </button>
            </div>
          </aside>
        </div>
      </section>
    `;

    medirBarraSuperior();

    const nombre = elemento<HTMLInputElement>('#nombre-cliente');
    nombre?.addEventListener('input', () => {
      estado.nombreCliente = nombre.value;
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
          void agregarPlantilla(plantilla);
        }
      });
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
          <small>
            ${escapeHtml(producto.unidad)}${(producto.opcionesPreparacion ?? []).length > 0 ? ' · Elegir preparación' : ''}
          </small>
        </span>
        <span class="producto-fila-cantidad" data-cantidad-producto="${producto.id}" aria-live="polite"></span>
        <span class="producto-fila-agregar" aria-hidden="true">+</span>
      </button>
    `).join('');

    lista.querySelectorAll<HTMLButtonElement>('[data-producto]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const producto = estado.productos.find((p) => p.id === Number(boton.dataset.producto));
        if (producto) {
          void agregarProducto(producto);
        }
      });
    });

    actualizarCantidadesProductos();
  }

  function elegirOpcionPreparacion(producto: Producto): Promise<string | null> {
    cerrarModalActivo?.();

    return new Promise((resolver) => {
      const opciones = producto.opcionesPreparacion ?? [];
      const identificador = `modal-preparacion-${producto.id}`;
      const fondo = document.createElement('div');
      fondo.className = 'modal-fondo';
      fondo.innerHTML = `
        <div class="modal-preparacion" role="dialog" aria-modal="true" aria-labelledby="${identificador}">
          <p class="etiqueta-superior">Preparación</p>
          <h2 id="${identificador}">${escapeHtml(producto.nombre)}</h2>
          <p class="texto-suave">Seleccione cómo desea prepararlo.</p>
          <div class="modal-opciones">
            ${opciones.map((opcion, indice) => `
              <button
                type="button"
                class="boton-opcion-preparacion"
                data-opcion-preparacion="${indice}"
              >${escapeHtml(opcion)}</button>
            `).join('')}
          </div>
          <button type="button" class="boton-secundario modal-cancelar">Cancelar</button>
        </div>
      `;

      let cerrada = false;
      const finalizar = (opcion: string | null): void => {
        if (cerrada) {
          return;
        }

        cerrada = true;
        cerrarModalActivo = null;
        document.removeEventListener('keydown', alPresionarTecla);
        document.body.classList.remove('modal-abierto');
        fondo.remove();
        resolver(opcion);
      };
      const cancelar = (): void => finalizar(null);
      const alPresionarTecla = (evento: KeyboardEvent): void => {
        if (evento.key === 'Escape') {
          evento.preventDefault();
          cancelar();
        }
      };

      cerrarModalActivo = cancelar;
      fondo.addEventListener('click', (evento) => {
        if (evento.target === fondo) {
          cancelar();
        }
      });
      fondo.querySelectorAll<HTMLButtonElement>('[data-opcion-preparacion]').forEach((boton) => {
        boton.addEventListener('click', () => {
          const indice = Number(boton.dataset.opcionPreparacion);
          finalizar(opciones[indice] ?? null);
        });
      });
      fondo.querySelector<HTMLButtonElement>('.modal-cancelar')?.addEventListener('click', cancelar);
      document.addEventListener('keydown', alPresionarTecla);

      document.body.appendChild(fondo);
      document.body.classList.add('modal-abierto');
      fondo.querySelector<HTMLButtonElement>('[data-opcion-preparacion]')?.focus();
    });
  }

  async function agregarProducto(producto: Producto): Promise<void> {
    let observaciones = '';
    if ((producto.opcionesPreparacion ?? []).length > 0) {
      const opcion = await elegirOpcionPreparacion(producto);
      if (limpiado || opcion === null) {
        return;
      }

      observaciones = opcion;
    }

    estado.lineas = agregarLinea(estado.lineas, {
      productoId: producto.id,
      nombre: producto.nombre,
      precioCentavos: producto.precioCentavos,
      cantidad: 1,
      observaciones,
    });
    guardarSiAplica();
    actualizarTodo();
  }

  async function agregarPlantilla(plantilla: Plantilla): Promise<void> {
    const nuevas: LineaCarrito[] = [];

    for (const componente of plantilla.componentes) {
      const producto = estado.productos.find((p) => p.id === componente.productoId);
      if (!producto) {
        continue;
      }

      let observaciones = '';
      if ((producto.opcionesPreparacion ?? []).length > 0) {
        const opcion = await elegirOpcionPreparacion(producto);
        if (limpiado || opcion === null) {
          return;
        }

        observaciones = opcion;
      }

      nuevas.push({
        productoId: producto.id,
        nombre: producto.nombre,
        precioCentavos: producto.precioCentavos,
        cantidad: componente.cantidad,
        observaciones,
      });
    }

    if (limpiado || nuevas.length === 0) {
      return;
    }

    for (const linea of nuevas) {
      estado.lineas = agregarLinea(estado.lineas, linea);
    }

    guardarSiAplica();
    actualizarTodo();
  }

  function actualizarTodo(): void {
    actualizarCantidadesProductos();
    actualizarOrden();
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

  function actualizarOrden(): void {
    const lineasContenedor = elemento<HTMLElement>('#orden-lineas');
    const total = elemento<HTMLElement>('#orden-total');
    const boton = elemento<HTMLButtonElement>('#confirmar-pedido');

    if (!lineasContenedor) {
      return;
    }

    if (estado.lineas.length === 0) {
      lineasContenedor.innerHTML = '<p class="orden-vacia">La orden está vacía. Toque + en un producto.</p>';
    } else {
      lineasContenedor.innerHTML = estado.lineas.map((linea, indice) => `
        <div class="orden-item">
          <span class="orden-item-texto">
            <span class="orden-item-nombre">${escapeHtml(linea.nombre)}</span>
            ${linea.observaciones.trim()
              ? `<small class="orden-item-observacion">${escapeHtml(linea.observaciones)}</small>`
              : ''}
          </span>
          <div class="control-cantidad">
            <button type="button" class="boton-cantidad" data-orden-accion="menos" data-indice="${indice}" aria-label="Quitar uno de ${escapeHtml(linea.nombre)}">−</button>
            <span aria-label="Cantidad">${linea.cantidad}</span>
            <button type="button" class="boton-cantidad" data-orden-accion="mas" data-indice="${indice}" aria-label="Agregar uno de ${escapeHtml(linea.nombre)}">+</button>
          </div>
        </div>
      `).join('');

      lineasContenedor.querySelectorAll<HTMLButtonElement>('[data-orden-accion]').forEach((control) => {
        control.addEventListener('click', () => {
          const indice = Number(control.dataset.indice);
          const accion = control.dataset.ordenAccion;
          if (accion === 'mas') {
            estado.lineas = cambiarCantidad(estado.lineas, indice, 1);
          } else if (accion === 'menos') {
            estado.lineas = cambiarCantidad(estado.lineas, indice, -1);
          }

          guardarSiAplica();
          actualizarTodo();
        });
      });
    }

    if (total) {
      total.textContent = formatearCordobas(calcularTotalCentavos(estado.lineas));
    }

    if (boton) {
      boton.disabled = estado.enviando || estado.lineas.length === 0;
      boton.textContent = estado.enviando ? 'Enviando…' : 'Confirmar pedido';
    }
  }

  function descartarBorrador(): void {
    borrarBorrador();
    estado.nombreCliente = '';
    estado.lineas = [];
    estado.claveIdempotencia = '';
    estado.borradorRecuperado = false;

    const nombre = elemento<HTMLInputElement>('#nombre-cliente');
    if (nombre) {
      nombre.value = '';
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
      toast('La orden está vacía. Agregue un producto.', 'error');
      return;
    }

    if (!estado.nombreCliente.trim()) {
      toast('El nombre del cliente es obligatorio.', 'error');
      const nombre = elemento<HTMLInputElement>('#nombre-cliente');
      nombre?.focus();
      nombre?.scrollIntoView({ behavior: 'smooth', block: 'center' });
      return;
    }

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
        if (excepcion.estado === 409) {
          toast(
            'La clave de este borrador ya fue usada con otros datos. Revise las órdenes registradas antes de crear otra comanda.',
            'error',
          );
        } else {
          toast(
            excepcion.detalle ? `${excepcion.message} ${excepcion.detalle}` : excepcion.message,
            'error',
          );
        }
      } else {
        toast('No se pudo confirmar el pedido. Intente de nuevo; se usará la misma clave para evitar duplicados.', 'error');
      }

      actualizarOrden();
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
      estado.claveIdempotencia = '';
      estado.resultado = null;
      estado.enviando = false;
      estado.borradorRecuperado = false;
      renderFormulario();
      window.scrollTo({ top: 0 });
    });

    contenedor.querySelector('#ver-ordenes')?.addEventListener('click', () => {
      navegar(`#/ordenes/${resultado.id}`);
    });
  }

  return limpiar;
}
