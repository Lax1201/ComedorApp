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
import { crearBorradorCopiado } from '../copia';
import {
  asegurarClave,
  asegurarClaveAdicion,
  borrarBorrador,
  borrarBorradorAdicion,
  guardarBorrador,
  guardarBorradorAdicion,
  leerBorrador,
  leerBorradorAdicion,
} from '../idempotencia';
import type {
  AdicionRespuesta,
  Borrador,
  Categoria,
  ClienteCredito,
  ComandaResumen,
  EstadoImpresion,
  LineaCarrito,
  Plantilla,
  Producto,
  TipoPedido,
} from '../models';
import {
  CARGO_EMPAQUE_POR_PLATO_CENTAVOS,
  MAX_CANTIDAD_PLATOS,
  normalizarCantidadPlatos,
} from '../reglas';
import { navegar, type Ruta } from '../router';
import { badgeImpresion, badgePago, escapeHtml, mostrarCargando, toast } from '../ui';
import {
  cerrarVistaPreviaTicket,
  mostrarVistaPreviaTicket,
} from '../vistaPreviaTicket';

type FiltroCatalogo = 'todos' | 'rapidos' | number;

function inicialesProducto(nombre: string): string {
  const palabras = nombre.trim().split(/\s+/).filter((palabra) => palabra.length > 0);
  if (palabras.length === 0) {
    return '?';
  }

  const primera = palabras[0]!.charAt(0);
  const segunda = palabras.length > 1 ? palabras[1]!.charAt(0) : '';
  return `${primera}${segunda}`.toUpperCase();
}

interface EstadoNuevo {
  tipo: TipoPedido;
  nombreCliente: string;
  lineas: LineaCarrito[];
  cantidadPlatos: number;
  claveIdempotencia: string;
  categorias: Categoria[];
  productos: Producto[];
  plantillas: Plantilla[];
  clientesCredito: ClienteCredito[];
  cargarCredito: boolean;
  clienteCreditoId: number | null;
  filtroActivo: FiltroCatalogo;
  resultado: ComandaResumen | null;
  resultadoAdicion: AdicionRespuesta | null;
  estadoImpresionAdicion: EstadoImpresion | null;
  comandaAdicion: ComandaResumen | null;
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

  const comandaAdicionId = ruta.agregarA ?? null;
  const esAdicion = comandaAdicionId !== null;

  const estado: EstadoNuevo = {
    tipo: ruta.tipo,
    nombreCliente: '',
    lineas: [],
    cantidadPlatos: 1,
    claveIdempotencia: '',
    categorias: [],
    productos: [],
    plantillas: [],
    clientesCredito: [],
    cargarCredito: false,
    clienteCreditoId: null,
    filtroActivo: 'todos',
    resultado: null,
    resultadoAdicion: null,
    estadoImpresionAdicion: null,
    comandaAdicion: null,
    enviando: false,
    borradorRecuperado: false,
    inicioPoll: 0,
  };

  const borradorInicial = leerBorrador();
  if (
    !esAdicion
    && borradorInicial
    && borradorInicial.tipo === ruta.tipo
    && (borradorInicial.lineas.length > 0 || borradorInicial.nombreCliente.trim().length > 0)
  ) {
    estado.nombreCliente = borradorInicial.nombreCliente;
    estado.lineas = borradorInicial.lineas;
    estado.cantidadPlatos = borradorInicial.cantidadPlatos;
    estado.claveIdempotencia = borradorInicial.claveIdempotencia;
    estado.clienteCreditoId = borradorInicial.clienteCreditoId ?? null;
    estado.cargarCredito = estado.clienteCreditoId !== null;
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
    cerrarVistaPreviaTicket();
    detenerPoll();
    window.removeEventListener('resize', medirBarraSuperior);
    observadorBarra?.disconnect();
  };

  window.addEventListener('resize', medirBarraSuperior);
  medirBarraSuperior();

  try {
    const [categorias, productos, plantillas, clientesCredito] = await Promise.all([
      api.categorias(),
      api.productos(),
      api.plantillas(),
      esAdicion ? Promise.resolve([]) : api.creditosClientes(true).catch(() => []),
    ]);

    if (limpiado) {
      return limpiar;
    }

    estado.clientesCredito = clientesCredito;

    if (esAdicion) {
      const detalle = await api.comanda(comandaAdicionId!);
      if (limpiado) {
        return limpiar;
      }

      const resumen = detalle.resumen;
      const cantidadPlatos = normalizarCantidadPlatos(
        detalle.cantidadPlatos ?? resumen.cantidadPlatos ?? 1,
      );
      if (
        (resumen.estadoPago !== 'SIN_PAGAR' && resumen.estadoPago !== 'A_CREDITO')
        || cantidadPlatos !== 1
      ) {
        contenedor.innerHTML = `
          <div class="mensaje-error">
            <strong>No se pueden agregar productos a esta comanda.</strong>
            <p>${resumen.estadoPago === 'PAGADA'
              ? 'La comanda ya está pagada.'
              : 'La comanda tiene varios platos iguales.'}</p>
            <a class="boton-primario" href="#/ordenes/${encodeURIComponent(resumen.id)}">Volver a la comanda</a>
          </div>
        `;
        return limpiar;
      }

      estado.comandaAdicion = resumen;
      estado.tipo = resumen.tipoPedido;
      estado.cantidadPlatos = 1;
      const borradorAdicion = leerBorradorAdicion();
      if (
        borradorAdicion
        && borradorAdicion.comandaId === resumen.id
        && borradorAdicion.lineas.length > 0
      ) {
        estado.lineas = borradorAdicion.lineas;
        estado.claveIdempotencia = borradorAdicion.claveIdempotencia;
        estado.borradorRecuperado = true;
      }

      document.title = `Adición a comanda ${String(resumen.numeroDiario).padStart(3, '0')} — Comedor`;
    } else if (estado.cargarCredito) {
      const cliente = estado.clientesCredito.find((c) => c.id === estado.clienteCreditoId);
      if (cliente) {
        estado.nombreCliente = cliente.nombre;
      } else {
        estado.cargarCredito = false;
        estado.clienteCreditoId = null;
      }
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
      : esAdicion
        ? 'No se pudo cargar la comanda.'
        : 'No se pudo cargar el catálogo.';
    contenedor.innerHTML = `
      <div class="mensaje-error">
        <strong>${escapeHtml(mensaje)}</strong>
        <p>${esAdicion ? 'Revise que la comanda exista y tenga conexión con el servidor.' : 'Revise la conexión con la laptop del comedor.'}</p>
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
      cantidadPlatos: estado.cantidadPlatos,
      claveIdempotencia: estado.claveIdempotencia,
      actualizadoEn: new Date().toISOString(),
      clienteCreditoId: estado.cargarCredito ? estado.clienteCreditoId : null,
    };
  }

  function guardarSiAplica(): void {
    if (esAdicion) {
      if (!comandaAdicionId) {
        return;
      }

      if (estado.lineas.length > 0) {
        guardarBorradorAdicion({
          comandaId: comandaAdicionId,
          lineas: estado.lineas,
          claveIdempotencia: estado.claveIdempotencia,
          actualizadoEn: new Date().toISOString(),
        });
      } else {
        borrarBorradorAdicion();
      }
      return;
    }

    if (estado.nombreCliente.trim() || estado.lineas.length > 0) {
      guardarBorrador(borradorActual());
    }
  }

  function renderFormulario(): void {
    document.title = esAdicion && estado.comandaAdicion
      ? `Adición a comanda ${String(estado.comandaAdicion.numeroDiario).padStart(3, '0')} — Comedor`
      : `Pedido ${etiquetaTipo(estado.tipo)} — Comedor`;

    const numeroComandaAdicion = estado.comandaAdicion
      ? String(estado.comandaAdicion.numeroDiario).padStart(3, '0')
      : '';

    const filtrosHtml = [
      `<button type="button" class="chip ${estado.filtroActivo === 'todos' ? 'chip-activo' : ''}" data-categoria="todos" data-filtro="todos">Todos</button>`,
      ...estado.categorias.map(
        (categoria) => `<button type="button" class="chip ${estado.filtroActivo === categoria.id ? 'chip-activo' : ''}" data-categoria="${categoria.id}" data-filtro="${categoria.id}">${escapeHtml(categoria.nombre)}</button>`,
      ),
      `<button type="button" class="chip chip-rapidos ${estado.filtroActivo === 'rapidos' ? 'chip-activo' : ''}" data-categoria="rapidos" data-filtro="rapidos">Rápidos</button>`,
    ].join('');

    const tituloPedido = esAdicion && estado.comandaAdicion
      ? `Agregar a Comanda #${numeroComandaAdicion} (${escapeHtml(estado.comandaAdicion.nombreCliente)})`
      : 'Nuevo pedido';

    const controlesCabecera = esAdicion
      ? `<div class="adicion-destino adicion-destino-compacto">
           <span class="badge estado-proceso">${escapeHtml(etiquetaTipo(estado.tipo))}</span>
           <span class="adicion-destino-texto">Comanda #${numeroComandaAdicion} · ${escapeHtml(estado.comandaAdicion?.nombreCliente ?? '')}</span>
           <small>Los productos nuevos se enviarán a cocina como una adición. No se modifica lo ya enviado.</small>
         </div>`
      : `<div class="selector-tipo-pedido" role="group" aria-label="Tipo de pedido">
           <button type="button" class="chip ${estado.tipo === 'PARA_AQUI' ? 'chip-activo' : ''}" data-tipo-pedido="PARA_AQUI">Comer aquí</button>
           <button type="button" class="chip ${estado.tipo === 'PARA_LLEVAR' ? 'chip-activo' : ''}" data-tipo-pedido="PARA_LLEVAR">Para llevar</button>
         </div>
         <label class="campo campo-nombre-pedido">
           <span class="pedido-campo-etiqueta">Nombre del cliente *</span>
           <input id="nombre-cliente" type="text" maxlength="80" autocomplete="off" placeholder="Nombre del cliente *" aria-label="Nombre del cliente *" value="${escapeHtml(estado.nombreCliente)}" ${estado.cargarCredito ? 'readonly' : ''} />
         </label>
         ${estado.clientesCredito.length > 0
           ? `<div class="credito-pedido">
                <label class="check-admin">
                  <input name="cargar-credito" id="cargar-credito" type="checkbox" ${estado.cargarCredito ? 'checked' : ''} />
                  <span>Cargar a crédito</span>
                </label>
                ${estado.cargarCredito
                  ? `<label class="campo campo-cliente-credito">
                       <span class="pedido-campo-etiqueta">Cliente con crédito *</span>
                       <select id="cliente-credito" required aria-label="Cliente con crédito *">
                         <option value="">Seleccione un cliente...</option>
                         ${estado.clientesCredito.map((cliente) => `<option value="${cliente.id}" ${cliente.id === estado.clienteCreditoId ? 'selected' : ''}>${escapeHtml(cliente.nombre)}</option>`).join('')}
                       </select>
                     </label>`
                  : ''}
              </div>`
           : ''}`;

    contenedor.innerHTML = `
      <section class="pagina-pedido pedido-unificado">
        <header class="pedido-cabecera">
          <a class="boton-volver" href="${esAdicion && estado.comandaAdicion ? `#/ordenes/${encodeURIComponent(estado.comandaAdicion.id)}` : '#/'}" aria-label="Volver">←</a>
          <div class="pedido-cabecera-titulo">
            <p class="etiqueta-superior" id="etiqueta-tipo-pedido">${esAdicion ? 'Adición a comanda' : escapeHtml(etiquetaTipo(estado.tipo))}</p>
            <h1>${tituloPedido}</h1>
          </div>
          <div class="pedido-cabecera-controles">
            ${controlesCabecera}
            ${estado.borradorRecuperado
              ? `<div class="banner-borrador" id="banner-borrador">
                   <div><strong>Borrador recuperado</strong><p>Puede continuar donde lo dejó.</p></div>
                   <button type="button" class="boton-texto" id="descartar-borrador">Descartar</button>
                 </div>`
              : ''}
          </div>
        </header>

        <div class="pedido-grid">
          <div class="pedido-columna-catalogo">
            <section class="bloque bloque-catalogo">
              <div class="titulo-bloque titulo-bloque-catalogo">
                <h2>Productos</h2>
                <small>Toque una tarjeta para agregar</small>
              </div>
              <div class="fila-chips" id="chips-categorias" role="tablist" aria-label="Filtros de productos">${filtrosHtml}</div>
              <div class="lista-productos-pedido cuadricula-productos" id="lista-productos-pedido"></div>
            </section>
          </div>

          <aside class="pedido-columna-orden" id="seccion-orden" aria-label="${esAdicion ? 'Adición a la comanda' : 'Orden actual'}">
            ${esAdicion && estado.comandaAdicion
              ? `<div class="orden-panel-destino">Comanda #${numeroComandaAdicion} · ${escapeHtml(estado.comandaAdicion.nombreCliente)}</div>`
              : ''}
            <div class="lista-revision" id="orden-lineas"></div>
            ${esAdicion
              ? ''
              : `<div class="orden-panel-platos">
                   <span class="orden-panel-platos-etiqueta">Platos:</span>
                   <div class="control-cantidad control-platos" role="group" aria-label="Cantidad de platos iguales">
                     <button type="button" class="boton-cantidad" id="platos-menos" aria-label="Quitar un plato">−</button>
                     <span id="platos-cantidad" aria-live="polite">${estado.cantidadPlatos}</span>
                     <button type="button" class="boton-cantidad" id="platos-mas" aria-label="Agregar un plato">+</button>
                   </div>
                 </div>`}
            <div class="orden-panel-pie">
              <div class="orden-panel-resumen">
                <span class="orden-panel-total">${esAdicion ? 'Subtotal adición' : 'Total'} <strong id="orden-total">${formatearCordobas(0)}</strong></span>
                <small id="orden-empaque" class="orden-panel-empaque" hidden>${esAdicion ? 'Empaque ya incluido' : `Empaque +${formatearCordobas(CARGO_EMPAQUE_POR_PLATO_CENTAVOS)}`}</small>
              </div>
              <button type="button" class="boton-primario" id="confirmar-pedido" disabled>
                ${esAdicion ? 'Confirmar adición' : 'Confirmar pedido'}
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

    elemento<HTMLInputElement>('#cargar-credito')?.addEventListener('change', (evento) => {
      const activo = (evento.currentTarget as HTMLInputElement).checked;
      estado.cargarCredito = activo;
      estado.clienteCreditoId = null;
      if (activo) {
        estado.nombreCliente = '';
      }
      guardarSiAplica();
      renderFormulario();
    });

    elemento<HTMLSelectElement>('#cliente-credito')?.addEventListener('change', (evento) => {
      const id = Number((evento.currentTarget as HTMLSelectElement).value);
      const cliente = estado.clientesCredito.find((item) => item.id === id) ?? null;
      estado.clienteCreditoId = cliente?.id ?? null;
      estado.nombreCliente = cliente?.nombre ?? '';
      guardarSiAplica();
      renderFormulario();
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-filtro]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const valor = boton.dataset.filtro ?? 'todos';
        estado.filtroActivo = valor === 'todos' || valor === 'rapidos' ? valor : Number(valor);
        actualizarChips();
        renderProductos();
      });
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-tipo-pedido]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const tipo = boton.dataset.tipoPedido === 'PARA_LLEVAR' ? 'PARA_LLEVAR' : 'PARA_AQUI';
        cambiarTipoPedido(tipo);
      });
    });

    elemento('#platos-menos')?.addEventListener('click', () => {
      cambiarCantidadPlatos(-1);
    });

    elemento('#platos-mas')?.addEventListener('click', () => {
      cambiarCantidadPlatos(1);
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

  function actualizarTipoPedidoUI(): void {
    contenedor.querySelectorAll<HTMLButtonElement>('[data-tipo-pedido]').forEach((boton) => {
      boton.classList.toggle('chip-activo', boton.dataset.tipoPedido === estado.tipo);
    });

    const etiqueta = elemento<HTMLElement>('#etiqueta-tipo-pedido');
    if (etiqueta) {
      etiqueta.textContent = etiquetaTipo(estado.tipo);
    }

    document.title = `Pedido ${etiquetaTipo(estado.tipo)} — Comedor`;
  }

  function cambiarTipoPedido(tipo: TipoPedido): void {
    if (estado.tipo === tipo) {
      return;
    }

    estado.tipo = tipo;
    try {
      window.history.replaceState(null, '', `#/nuevo?tipo=${tipo}`);
    } catch {
      // En entornos sin historial la pantalla sigue funcionando en memoria.
    }

    actualizarTipoPedidoUI();
    guardarSiAplica();
    actualizarTodo();
  }

  function cambiarCantidadPlatos(delta: number): void {
    const nueva = normalizarCantidadPlatos(estado.cantidadPlatos + delta);
    if (nueva === estado.cantidadPlatos) {
      return;
    }

    estado.cantidadPlatos = nueva;
    guardarSiAplica();
    actualizarTodo();
  }

  function actualizarChips(): void {
    contenedor.querySelectorAll<HTMLButtonElement>('[data-filtro]').forEach((boton) => {
      const valor = boton.dataset.filtro ?? 'todos';
      const activo = valor === 'todos'
        ? estado.filtroActivo === 'todos'
        : valor === 'rapidos'
          ? estado.filtroActivo === 'rapidos'
          : estado.filtroActivo === Number(valor);
      boton.classList.toggle('chip-activo', activo);
    });
  }

  function renderProductos(): void {
    const lista = elemento<HTMLElement>('#lista-productos-pedido');
    if (!lista) {
      return;
    }

    if (estado.filtroActivo === 'rapidos') {
      renderPlantillasRapidas(lista);
      return;
    }

    const visibles = estado.filtroActivo === 'todos'
      ? estado.productos
      : estado.productos.filter((producto) => producto.categoriaId === estado.filtroActivo);

    if (visibles.length === 0) {
      lista.innerHTML = '<p class="texto-suave">No hay productos activos en esta categoría.</p>';
      return;
    }

    lista.innerHTML = visibles.map((producto) => {
      const imagenUrl = producto.imagenUrl?.trim() ? producto.imagenUrl.trim() : null;
      const iniciales = inicialesProducto(producto.nombre);
      const tienePreparacion = (producto.opcionesPreparacion ?? []).length > 0;
      return `
        <button type="button" class="producto-tarjeta" data-producto="${producto.id}" aria-label="Agregar ${escapeHtml(producto.nombre)}">
          <span class="producto-tarjeta-imagen">
            ${imagenUrl ? `<img src="${escapeHtml(imagenUrl)}" alt="" decoding="async" />` : ''}
            <span class="producto-tarjeta-placeholder" ${imagenUrl ? 'hidden' : ''} aria-hidden="true">${escapeHtml(iniciales)}</span>
          </span>
          <span class="producto-tarjeta-cantidad" data-cantidad-producto="${producto.id}" aria-live="polite"></span>
          <span class="producto-tarjeta-cuerpo">
            <strong class="producto-tarjeta-nombre">${escapeHtml(producto.nombre)}</strong>
            ${tienePreparacion ? '<span class="producto-tarjeta-preparacion">Elegir preparación</span>' : ''}
          </span>
        </button>
      `;
    }).join('');

    lista.querySelectorAll<HTMLButtonElement>('.producto-tarjeta').forEach((boton) => {
      const imagen = boton.querySelector<HTMLImageElement>('img');
      const placeholder = boton.querySelector<HTMLElement>('.producto-tarjeta-placeholder');
      imagen?.addEventListener('error', () => {
        imagen.hidden = true;
        if (placeholder) {
          placeholder.hidden = false;
        }

        boton.classList.add('producto-tarjeta-sin-imagen');
      });
      boton.addEventListener('click', () => {
        const producto = estado.productos.find((p) => p.id === Number(boton.dataset.producto));
        if (producto) {
          void agregarProducto(producto);
        }
      });
    });

    actualizarCantidadesProductos();
  }

  function renderPlantillasRapidas(lista: HTMLElement): void {
    if (estado.plantillas.length === 0) {
      lista.innerHTML = '<p class="texto-suave">No hay platos rápidos configurados.</p>';
      return;
    }

    lista.innerHTML = estado.plantillas.map((plantilla) => `
      <button type="button" class="tarjeta-plantilla producto-tarjeta-rapida" data-plantilla="${plantilla.id}">
        <span class="producto-tarjeta-rapida-etiqueta">Rápido</span>
        <strong>${escapeHtml(plantilla.nombre)}</strong>
        <span>${escapeHtml(plantilla.componentes.map((c) => `${c.cantidad} × ${c.nombreProducto}`).join(' · '))}</span>
        <b>${formatearCordobas(plantilla.precioTotalCentavos)}</b>
      </button>
    `).join('');

    lista.querySelectorAll<HTMLButtonElement>('[data-plantilla]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const plantilla = estado.plantillas.find((p) => p.id === Number(boton.dataset.plantilla));
        if (plantilla) {
          void agregarPlantilla(plantilla);
        }
      });
    });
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
      insignia.classList.toggle('producto-tarjeta-cantidad-visible', cantidad > 0);
      insignia.closest<HTMLElement>('.producto-tarjeta')?.classList.toggle('producto-tarjeta-en-orden', cantidad > 0);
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
      lineasContenedor.innerHTML = esAdicion
        ? '<p class="orden-vacia">La adición está vacía. Toque + en un producto.</p>'
        : '<p class="orden-vacia">La orden está vacía. Toque + en un producto.</p>';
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

    const cantidadPlatosUI = elemento<HTMLElement>('#platos-cantidad');
    if (cantidadPlatosUI) {
      cantidadPlatosUI.textContent = String(estado.cantidadPlatos);
    }

    const menosPlatos = elemento<HTMLButtonElement>('#platos-menos');
    if (menosPlatos) {
      menosPlatos.disabled = estado.cantidadPlatos <= 1;
    }

    const masPlatos = elemento<HTMLButtonElement>('#platos-mas');
    if (masPlatos) {
      masPlatos.disabled = estado.cantidadPlatos >= MAX_CANTIDAD_PLATOS;
    }

    const avisoEmpaque = elemento<HTMLElement>('#orden-empaque');
    if (esAdicion) {
      if (avisoEmpaque) {
        avisoEmpaque.hidden = estado.tipo !== 'PARA_LLEVAR';
        avisoEmpaque.textContent = 'Empaque ya incluido';
      }

      if (total) {
        total.textContent = formatearCordobas(calcularTotalCentavos(estado.lineas));
      }
    } else {
      const empaquePorPlato = estado.tipo === 'PARA_LLEVAR' && estado.lineas.length > 0
        ? CARGO_EMPAQUE_POR_PLATO_CENTAVOS
        : 0;
      if (avisoEmpaque) {
        avisoEmpaque.hidden = empaquePorPlato === 0;
        if (empaquePorPlato > 0) {
          avisoEmpaque.textContent = estado.cantidadPlatos > 1
            ? `Empaque (${estado.cantidadPlatos} × ${formatearCordobas(empaquePorPlato)})`
            : `Empaque +${formatearCordobas(empaquePorPlato)}`;
        }
      }

      if (total) {
        const subtotalArticulos = calcularTotalCentavos(estado.lineas);
        total.textContent = formatearCordobas(
          (subtotalArticulos + empaquePorPlato) * estado.cantidadPlatos,
        );
      }
    }

    if (boton) {
      boton.disabled = estado.enviando || estado.lineas.length === 0;
      boton.textContent = estado.enviando
        ? 'Enviando…'
        : esAdicion
          ? 'Confirmar adición'
          : 'Confirmar pedido';
    }
  }

  function descartarBorrador(): void {
    if (esAdicion) {
      borrarBorradorAdicion();
    } else {
      borrarBorrador();
    }

    estado.nombreCliente = '';
    estado.lineas = [];
    estado.cantidadPlatos = 1;
    estado.claveIdempotencia = '';
    estado.borradorRecuperado = false;
    estado.cargarCredito = false;
    estado.clienteCreditoId = null;

    const nombre = elemento<HTMLInputElement>('#nombre-cliente');
    if (nombre) {
      nombre.value = '';
    }

    elemento<HTMLElement>('#banner-borrador')?.remove();
    renderFormulario();
    toast('Borrador descartado.');
  }

  async function confirmar(): Promise<void> {
    if (estado.enviando) {
      return;
    }

    if (esAdicion) {
      await confirmarAdicion();
      return;
    }

    if (estado.lineas.length === 0) {
      toast('La orden está vacía. Agregue un producto.', 'error');
      return;
    }

    if (estado.cargarCredito) {
      const cliente = estado.clientesCredito.find((item) => item.id === estado.clienteCreditoId);
      if (!estado.clienteCreditoId || !cliente) {
        toast('Seleccione un cliente de crédito activo.', 'error');
        const selector = elemento<HTMLSelectElement>('#cliente-credito');
        selector?.focus();
        return;
      }

      estado.nombreCliente = cliente.nombre;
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

  async function confirmarAdicion(): Promise<void> {
    if (!comandaAdicionId) {
      return;
    }

    if (estado.lineas.length === 0) {
      toast('Agregue al menos un producto a la adición.', 'error');
      return;
    }

    const conClave = asegurarClaveAdicion({
      comandaId: comandaAdicionId,
      lineas: estado.lineas,
      claveIdempotencia: estado.claveIdempotencia,
      actualizadoEn: new Date().toISOString(),
    });
    estado.claveIdempotencia = conClave.claveIdempotencia;
    guardarBorradorAdicion(conClave);

    estado.enviando = true;
    actualizarOrden();

    try {
      const resultado = await api.crearAdicion(
        comandaAdicionId,
        estado.lineas,
        estado.claveIdempotencia,
      );
      if (limpiado) {
        return;
      }

      borrarBorradorAdicion();
      estado.resultadoAdicion = resultado;
      estado.estadoImpresionAdicion = resultado.comanda.estadoImpresion;
      estado.enviando = false;
      estado.borradorRecuperado = false;
      renderResultadoAdicion();
      iniciarPollAdicion(resultado.comandaId, resultado.trabajoImpresionId);

      if (resultado.reutilizada) {
        toast('La adición ya estaba registrada; se recuperó sin duplicar.');
      }
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      estado.enviando = false;
      if (excepcion instanceof ErrorApi) {
        toast(
          excepcion.detalle ? `${excepcion.message} ${excepcion.detalle}` : excepcion.message,
          'error',
        );
      } else {
        toast(
          'No se pudo confirmar la adición. Intente de nuevo; se usará la misma clave para evitar duplicados.',
          'error',
        );
      }

      actualizarOrden();
    }
  }

  function iniciarPollAdicion(comandaId: string, trabajoId: string): void {
    detenerPoll();
    estado.inicioPoll = Date.now();

    const consultar = async (): Promise<void> => {
      if (limpiado || !estado.resultadoAdicion) {
        detenerPoll();
        return;
      }

      try {
        const detalle = await api.comanda(comandaId);
        if (limpiado || !estado.resultadoAdicion) {
          return;
        }

        const trabajo = detalle.trabajos.find((item) => item.id === trabajoId);
        estado.resultadoAdicion = {
          ...estado.resultadoAdicion,
          comanda: detalle.resumen,
        };
        estado.estadoImpresionAdicion = trabajo?.estado ?? detalle.resumen.estadoImpresion;
        renderResultadoAdicion();

        if (
          estadoImpresionFinal(estado.estadoImpresionAdicion)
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

  function renderResultadoAdicion(): void {
    const resultado = estado.resultadoAdicion;
    if (!resultado) {
      renderFormulario();
      return;
    }

    const estadoImpresion = estado.estadoImpresionAdicion ?? resultado.comanda.estadoImpresion;
    const final = estadoImpresionFinal(estadoImpresion);
    contenedor.innerHTML = `
      <section class="pagina-resultado">
        <p class="etiqueta-superior">Adición #${resultado.numeroRonda}</p>
        <h1>Comanda ${String(resultado.comanda.numeroDiario).padStart(3, '0')}</h1>
        <p class="texto-suave">${escapeHtml(resultado.comanda.nombreCliente)} · Nuevo total ${formatearCordobas(resultado.comanda.totalCentavos)}</p>
        <p class="texto-suave pequeno">Subtotal adición: ${formatearCordobas(resultado.subtotalCentavos)}</p>

        ${resultado.reutilizada
          ? `<div class="aviso">Esta adición ya estaba registrada; se recuperó sin duplicar.</div>`
          : ''}

        <div class="tarjeta-impresion">
          <div class="fila-estado">
            <span>Estado de impresión de la adición</span>
            ${badgeImpresion(estadoImpresion)}
          </div>
          <p>${escapeHtml(descripcionImpresion(estadoImpresion))}</p>
          ${final ? '' : '<p class="texto-suave pequeno">Actualizando el estado automáticamente…</p>'}
        </div>

        <div class="acciones-resultado">
          <button type="button" class="boton-primario" id="volver-comanda">Volver a la comanda</button>
          <button type="button" class="boton-secundario" id="ir-inicio">Ir al inicio</button>
        </div>
      </section>
    `;

    contenedor.querySelector('#volver-comanda')?.addEventListener('click', () => {
      detenerPoll();
      navegar(`#/ordenes/${encodeURIComponent(resultado.comandaId)}`);
    });

    contenedor.querySelector('#ir-inicio')?.addEventListener('click', () => {
      detenerPoll();
      navegar('#/');
    });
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
        <p class="texto-suave">${escapeHtml(resultado.nombreCliente)} · ${formatearCordobas(resultado.totalCentavos)} ${badgePago(resultado.estadoPago)}</p>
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
          <button type="button" class="boton-secundario" id="ver-ticket">Ver ticket</button>
          <button type="button" class="boton-secundario" id="repetir-pedido">Repetir para otro cliente</button>
          <button type="button" class="boton-primario" id="nuevo-pedido">Nuevo pedido</button>
          <button type="button" class="boton-secundario" id="ver-ordenes">Ver órdenes</button>
        </div>
      </section>
    `;

    contenedor.querySelector('#ver-ticket')?.addEventListener('click', () => {
      void verTicketComanda(resultado.id);
    });

    contenedor.querySelector('#repetir-pedido')?.addEventListener('click', () => {
      detenerPoll();
      const copia = crearBorradorCopiado(resultado.tipoPedido, estado.lineas, estado.cantidadPlatos);
      estado.tipo = copia.tipo;
      estado.nombreCliente = copia.nombreCliente;
      estado.lineas = copia.lineas;
      estado.cantidadPlatos = copia.cantidadPlatos;
      estado.claveIdempotencia = copia.claveIdempotencia;
      estado.resultado = null;
      estado.enviando = false;
      estado.borradorRecuperado = false;
      guardarBorrador(copia);
      try {
        window.history.replaceState(null, '', `#/nuevo?tipo=${copia.tipo}`);
      } catch {
        // En entornos sin historial la pantalla sigue funcionando en memoria.
      }
      renderFormulario();
      window.scrollTo({ top: 0 });
    });

    contenedor.querySelector('#nuevo-pedido')?.addEventListener('click', () => {
      detenerPoll();
      estado.nombreCliente = '';
      estado.lineas = [];
      estado.cantidadPlatos = 1;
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

  async function verTicketComanda(comandaId: string): Promise<void> {
    try {
      const vista = await api.vistaPreviaComanda(comandaId);
      if (limpiado) {
        return;
      }

      mostrarVistaPreviaTicket(vista.titulo, vista.texto);
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      toast(
        excepcion instanceof ErrorApi ? excepcion.message : 'No se pudo mostrar el ticket.',
        'error',
      );
    }
  }

  return limpiar;
}
