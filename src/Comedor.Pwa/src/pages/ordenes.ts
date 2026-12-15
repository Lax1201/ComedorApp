import { api, ErrorApi } from '../api';
import { crearBorradorCopiado, lineasParaCopiar } from '../copia';
import { guardarBorrador } from '../idempotencia';
import { normalizarCantidadPlatos } from '../reglas';
import {
  badgeImpresion,
  badgePago,
  escapeHtml,
  mostrarCargando,
  toast,
} from '../ui';
import {
  descripcionImpresion,
  etiquetaTipo,
  etiquetaTrabajoImpresion,
  formatearCordobas,
  formatearFechaHora,
  formatearFechaOperativa,
  textoAdvertenciaReimpresion,
} from '../format';
import type { ComandaDetalle, EstadoPago, ListaComandas } from '../models';
import { navegar, type Ruta } from '../router';
import {
  cerrarVistaPreviaTicket,
  mostrarVistaPreviaTicket,
} from '../vistaPreviaTicket';

interface FiltrosOrdenes {
  fecha: string;
  estadoPago: '' | EstadoPago;
  q: string;
  pagina: number;
}

function fechaLocalHoy(): string {
  const fecha = new Date();
  const anio = fecha.getFullYear();
  const mes = String(fecha.getMonth() + 1).padStart(2, '0');
  const dia = String(fecha.getDate()).padStart(2, '0');
  return `${anio}-${mes}-${dia}`;
}

function trabajoEnCurso(comanda: ComandaDetalle): boolean {
  return comanda.trabajos.some((trabajo) =>
    trabajo.estado === 'PENDIENTE' || trabajo.estado === 'EN_PROCESO' || trabajo.estado === 'ENVIADO',
  );
}

function tarjetaComanda(comanda: ComandaDetalle['resumen']): string {
  return `
    <a class="tarjeta-orden" href="#/ordenes/${encodeURIComponent(comanda.id)}">
      <div class="orden-cabecera">
        <strong>#${String(comanda.numeroDiario).padStart(3, '0')} · ${escapeHtml(comanda.nombreCliente)}</strong>
        ${badgePago(comanda.estadoPago)}
      </div>
      <p class="texto-suave pequeno">${escapeHtml(etiquetaTipo(comanda.tipoPedido))} · ${formatearFechaHora(comanda.fechaCreacion)}</p>
      <div class="orden-pie">
        <span class="total-orden">${formatearCordobas(comanda.totalCentavos)}</span>
        ${badgeImpresion(comanda.estadoImpresion)}
      </div>
    </a>
  `;
}

export async function renderOrdenes(
  contenedor: HTMLElement,
  ruta: Extract<Ruta, { nombre: 'ordenes' }>,
): Promise<() => void> {
  if (ruta.id) {
    return renderDetalle(contenedor, ruta.id);
  }

  return renderLista(contenedor);
}

async function renderLista(contenedor: HTMLElement): Promise<() => void> {
  mostrarCargando(contenedor, 'Cargando órdenes…');
  document.title = 'Órdenes — Comedor';

  let fechaHoy = fechaLocalHoy();
  try {
    const salud = await api.salud();
    fechaHoy = salud.fechaOperativa;
  } catch {
    // Se usa la fecha local como respaldo.
  }

  const filtros: FiltrosOrdenes = {
    fecha: fechaHoy,
    estadoPago: '',
    q: '',
    pagina: 1,
  };

  let limpiado = false;
  let cargando = false;

  const cargar = async (): Promise<void> => {
    if (limpiado) {
      return;
    }

    cargando = true;
    render();

    try {
      const lista = await api.comandas({
        fecha: filtros.q ? undefined : filtros.fecha,
        estadoPago: filtros.estadoPago || undefined,
        q: filtros.q || undefined,
        pagina: filtros.pagina,
      });

      if (limpiado) {
        return;
      }

      cargando = false;
      renderListaConDatos(lista);
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      cargando = false;
      const mensaje = excepcion instanceof ErrorApi
        ? excepcion.message
        : 'No se pudieron cargar las órdenes.';
      contenedor.innerHTML = `
        <section class="pagina-simple">
          <a class="boton-volver" href="#/ordenes" aria-label="Recargar">←</a>
          <h1>Órdenes</h1>
          <div class="mensaje-error">
            <strong>${escapeHtml(mensaje)}</strong>
            ${excepcion instanceof ErrorApi && excepcion.detalle ? `<p>${escapeHtml(excepcion.detalle)}</p>` : ''}
            <button type="button" class="boton-primario" id="reintentar-ordenes">Reintentar</button>
          </div>
        </section>
      `;
      contenedor.querySelector('#reintentar-ordenes')?.addEventListener('click', () => {
        void cargar();
      });
    }
  };

  function render(): void {
    if (limpiado) {
      return;
    }

    contenedor.innerHTML = `
      <section class="pagina-ordenes">
        <div class="barra-pagina">
          <a class="boton-volver" href="#/" aria-label="Volver al inicio">←</a>
          <div>
            <p class="etiqueta-superior">Historial</p>
            <h1>Órdenes</h1>
          </div>
        </div>

        <div class="barra-filtros">
          <label class="grupo-filtro">
            <span>Fecha operativa</span>
            <input type="date" id="filtro-fecha" value="${escapeHtml(filtros.fecha)}" />
          </label>
          <label class="grupo-filtro">
            <span>Pago</span>
            <select id="filtro-pago">
              <option value="">Todos</option>
              <option value="SIN_PAGAR" ${filtros.estadoPago === 'SIN_PAGAR' ? 'selected' : ''}>Sin pagar</option>
              <option value="A_CREDITO" ${filtros.estadoPago === 'A_CREDITO' ? 'selected' : ''}>A crédito</option>
              <option value="PAGADA" ${filtros.estadoPago === 'PAGADA' ? 'selected' : ''}>Pagadas</option>
            </select>
          </label>
          <label class="grupo-filtro grupo-busqueda">
            <span>Buscar por número o nombre</span>
            <div class="fila-busqueda">
              <input type="search" id="filtro-q" maxlength="80" placeholder="Ej. 12 o Peña" value="${escapeHtml(filtros.q)}" />
              <button type="button" class="boton-primario" id="buscar">Buscar</button>
            </div>
          </label>
          <div class="fila-botones">
            <button type="button" class="boton-secundario" id="hoy">Hoy</button>
            <button type="button" class="boton-secundario" id="actualizar">Actualizar</button>
          </div>
        </div>

        ${filtros.q ? '<p class="texto-suave pequeno">La búsqueda por número o nombre revisa todas las fechas.</p>' : ''}
        <div id="resultado-ordenes">
          <p class="cargando">${cargando ? 'Buscando…' : 'Cargando…'}</p>
        </div>
      </section>
    `;

    conectarFiltros();
    if (!cargando) {
      contenedor.querySelector('#resultado-ordenes')!.innerHTML = '<p class="cargando">Cargando…</p>';
    }
  }

  function renderListaConDatos(lista: ListaComandas): void {
    const resultado = contenedor.querySelector<HTMLElement>('#resultado-ordenes');
    if (!resultado) {
      return;
    }

    if (lista.items.length === 0) {
      resultado.innerHTML = `
        <div class="vacio">
          <strong>No hay órdenes para mostrar.</strong>
          <p>Registre un pedido o cambie los filtros.</p>
          <a class="boton-primario" href="#/nuevo?tipo=PARA_AQUI">Registrar pedido</a>
        </div>
      `;
      return;
    }

    const totalPaginas = Math.max(1, Math.ceil(lista.total / lista.tamanoPagina));
    resultado.innerHTML = `
      <div class="lista-ordenes">
        ${lista.items.map(tarjetaComanda).join('')}
      </div>
      <div class="paginacion">
        <button type="button" class="boton-secundario" id="pagina-anterior" ${filtros.pagina <= 1 ? 'disabled' : ''}>Anterior</button>
        <span>Página ${lista.pagina} de ${totalPaginas} · ${lista.total} orden(es)</span>
        <button type="button" class="boton-secundario" id="pagina-siguiente" ${filtros.pagina >= totalPaginas ? 'disabled' : ''}>Siguiente</button>
      </div>
    `;

    resultado.querySelector('#pagina-anterior')?.addEventListener('click', () => {
      filtros.pagina = Math.max(1, filtros.pagina - 1);
      void cargar();
    });
    resultado.querySelector('#pagina-siguiente')?.addEventListener('click', () => {
      filtros.pagina += 1;
      void cargar();
    });
  }

  function conectarFiltros(): void {
    const entradaFecha = contenedor.querySelector<HTMLInputElement>('#filtro-fecha');
    const selectorPago = contenedor.querySelector<HTMLSelectElement>('#filtro-pago');
    const entradaQ = contenedor.querySelector<HTMLInputElement>('#filtro-q');

    entradaFecha?.addEventListener('change', () => {
      filtros.fecha = entradaFecha.value || fechaHoy;
      filtros.pagina = 1;
      if (filtros.q) {
        filtros.q = '';
      }
      void cargar();
    });

    selectorPago?.addEventListener('change', () => {
      filtros.estadoPago = selectorPago.value as FiltrosOrdenes['estadoPago'];
      filtros.pagina = 1;
      void cargar();
    });

    const buscar = (): void => {
      const valor = entradaQ?.value.trim() ?? '';
      filtros.q = valor;
      filtros.pagina = 1;
      if (valor) {
        filtros.fecha = '';
      } else {
        filtros.fecha = fechaHoy;
      }
      void cargar();
    };

    contenedor.querySelector('#buscar')?.addEventListener('click', buscar);
    entradaQ?.addEventListener('keydown', (evento) => {
      if (evento.key === 'Enter') {
        evento.preventDefault();
        buscar();
      }
    });

    contenedor.querySelector('#hoy')?.addEventListener('click', () => {
      filtros.fecha = fechaHoy;
      filtros.q = '';
      filtros.estadoPago = '';
      filtros.pagina = 1;
      void cargar();
    });

    contenedor.querySelector('#actualizar')?.addEventListener('click', () => {
      void cargar();
    });
  }

  await cargar();
  return () => {
    limpiado = true;
  };
}

async function renderDetalle(contenedor: HTMLElement, id: string): Promise<() => void> {
  mostrarCargando(contenedor, 'Cargando comanda…');
  document.title = 'Comanda — Comedor';

  let limpiado = false;
  let temporizador: number | undefined;
  let inicioPoll = 0;
  let comanda: ComandaDetalle | null = null;
  let cerrarModalCredito: (() => void) | null = null;

  const detenerPoll = (): void => {
    if (temporizador !== undefined) {
      window.clearInterval(temporizador);
      temporizador = undefined;
    }
  };

  const cargar = async (silencioso = false): Promise<void> => {
    if (!silencioso) {
      mostrarCargando(contenedor, 'Cargando comanda…');
    }

    try {
      const detalle = await api.comanda(id);
      if (limpiado) {
        return;
      }

      comanda = detalle;
      render();
      ajustarPoll();
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      const mensaje = excepcion instanceof ErrorApi ? excepcion.message : 'No se pudo cargar la comanda.';
      contenedor.innerHTML = `
        <section class="pagina-simple">
          <a class="boton-volver" href="#/ordenes" aria-label="Volver">←</a>
          <h1>Comanda</h1>
          <div class="mensaje-error">
            <strong>${escapeHtml(mensaje)}</strong>
            ${excepcion instanceof ErrorApi && excepcion.detalle ? `<p>${escapeHtml(excepcion.detalle)}</p>` : ''}
            <a class="boton-secundario" href="#/ordenes">Volver a órdenes</a>
          </div>
        </section>
      `;
    }
  };

  function ajustarPoll(): void {
    if (!comanda) {
      return;
    }

    if (!trabajoEnCurso(comanda)) {
      detenerPoll();
      return;
    }

    if (temporizador !== undefined) {
      return;
    }

    inicioPoll = Date.now();
    temporizador = window.setInterval(() => {
      if (Date.now() - inicioPoll > 60000) {
        detenerPoll();
        return;
      }

      void cargar(true);
    }, 2000);
  }

  function render(): void {
    if (!comanda || limpiado) {
      return;
    }

    const resumen = comanda.resumen;
    const cantidadPlatos = normalizarCantidadPlatos(
      comanda.cantidadPlatos ?? resumen.cantidadPlatos ?? 1,
    );
    const puedeAgregar = (resumen.estadoPago === 'SIN_PAGAR' || resumen.estadoPago === 'A_CREDITO')
      && cantidadPlatos === 1;
    const puedePasarCredito = resumen.estadoPago === 'SIN_PAGAR';
    const enCurso = trabajoEnCurso(comanda);
    const lineas = comanda.lineas.map((linea) => `
      <div class="linea-orden">
        <div>
          <strong>${linea.cantidad} × ${escapeHtml(linea.nombreProducto)}${linea.numeroRonda > 1
            ? ` <span class="etiqueta-ronda">Adición #${linea.numeroRonda}</span>`
            : ''}</strong>
          ${linea.observaciones ? `<p class="texto-suave pequeno">${escapeHtml(linea.observaciones)}</p>` : ''}
        </div>
        <span>${formatearCordobas(linea.subtotalCentavos)}</span>
      </div>
    `).join('');

    const empaque = resumen.cargoEmpaqueCentavos > 0
      ? `<div class="linea-orden linea-orden-empaque">
           <span>Empaque para llevar${cantidadPlatos > 1
             ? ` (${cantidadPlatos} × ${formatearCordobas(resumen.cargoEmpaqueCentavos / cantidadPlatos)})`
             : ''} — ${formatearCordobas(resumen.cargoEmpaqueCentavos)}</span>
         </div>`
      : '';

    const trabajos = comanda.trabajos.length === 0
      ? '<p class="texto-suave">Sin trabajos de impresión registrados.</p>'
      : comanda.trabajos.map((trabajo) => {
          const etiquetaTrabajo = trabajo.tipoImpresion === 'ADICION'
            ? `${etiquetaTrabajoImpresion(trabajo.tipoImpresion)} #${trabajo.numeroRonda}`
            : etiquetaTrabajoImpresion(trabajo.tipoImpresion);
          return `
          <article class="trabajo">
            <div class="orden-cabecera">
              <strong>${escapeHtml(etiquetaTrabajo)} · intento ${trabajo.numeroIntento}</strong>
              ${badgeImpresion(trabajo.estado)}
            </div>
            <p class="texto-suave pequeno">
              Creado: ${formatearFechaHora(trabajo.fechaCreacion)}
              ${trabajo.fechaEnvio ? ` · Enviado: ${formatearFechaHora(trabajo.fechaEnvio)}` : ''}
              ${trabajo.fechaResultado ? ` · Resultado: ${formatearFechaHora(trabajo.fechaResultado)}` : ''}
            </p>
            ${trabajo.idTransporte ? `<p class="texto-suave pequeno">Trabajo del spooler: ${escapeHtml(trabajo.idTransporte)}</p>` : ''}
            ${trabajo.mensajeError ? `<p class="texto-error">${escapeHtml(trabajo.mensajeError)}</p>` : ''}
          </article>
        `;
        }).join('');

    contenedor.innerHTML = `
      <section class="detalle-orden">
        <div class="barra-pagina">
          <a class="boton-volver" href="#/ordenes" aria-label="Volver">←</a>
          <div>
            <p class="etiqueta-superior">${escapeHtml(etiquetaTipo(resumen.tipoPedido))}</p>
            <h1>Comanda ${String(resumen.numeroDiario).padStart(3, '0')}</h1>
          </div>
        </div>

        <div class="ficha-orden">
          <div class="fila-estado">
            <span>Cliente</span>
            <strong>${escapeHtml(resumen.nombreCliente)}</strong>
          </div>
          ${cantidadPlatos > 1
            ? `<div class="fila-estado">
                 <span>Cantidad de platos</span>
                 <strong>${cantidadPlatos} platos iguales</strong>
               </div>`
            : ''}
          <div class="fila-estado">
            <span>Fecha operativa</span>
            <strong>${formatearFechaOperativa(resumen.fechaOperativa)}</strong>
          </div>
          <div class="fila-estado">
            <span>Registrada</span>
            <strong>${formatearFechaHora(resumen.fechaCreacion)}</strong>
          </div>
          <div class="fila-estado">
            <span>Pago</span>
            <span class="fila-badges">${badgePago(resumen.estadoPago)}${resumen.fechaPago ? `<small class="texto-suave">${formatearFechaHora(resumen.fechaPago)}</small>` : ''}</span>
          </div>
          ${resumen.clienteCreditoId
            ? `<div class="fila-estado">
                 <span>Cuenta de crédito</span>
                 <a href="#/creditos/${resumen.clienteCreditoId}">Ver cuenta</a>
               </div>`
            : ''}
          <div class="fila-estado">
            <span>Impresión</span>
            ${badgeImpresion(resumen.estadoImpresion)}
          </div>
          <p class="texto-suave pequeno">${escapeHtml(descripcionImpresion(resumen.estadoImpresion))}</p>
        </div>

        <section class="bloque">
          <h2>Productos</h2>
          <div class="lineas-orden">${lineas}${empaque}</div>
          <div class="fila-estado total-detalle">
            <span>Total</span>
            <strong>${formatearCordobas(resumen.totalCentavos)}</strong>
          </div>
        </section>

        <section class="bloque">
          <h2>Trabajos de impresión</h2>
          <div class="trabajos">${trabajos}</div>
        </section>

        <div class="acciones-orden">
          ${resumen.estadoPago === 'SIN_PAGAR'
            ? '<button type="button" class="boton-primario" id="marcar-pagada">Marcar como PAGADA</button>'
            : resumen.estadoPago === 'A_CREDITO'
              ? '<p class="texto-suave pequeno">Comanda a crédito: los pagos se registran como abonos en Créditos.</p>'
              : '<p class="texto-suave pequeno">La comanda ya está pagada. Esta acción no se puede deshacer.</p>'}
          ${puedePasarCredito
            ? '<button type="button" class="boton-secundario" id="pasar-credito">Pasar a crédito</button>'
            : ''}
          ${puedeAgregar
            ? '<button type="button" class="boton-secundario" id="agregar-productos">Agregar productos</button>'
            : ''}
          <button type="button" class="boton-secundario" id="ver-ticket">Ver ticket</button>
          <button type="button" class="boton-secundario" id="copiar-pedido">Copiar a nuevo pedido</button>
          <button type="button" class="boton-secundario" id="reimprimir" ${enCurso ? 'disabled' : ''}>
            ${enCurso ? 'Impresión en curso…' : 'Reimprimir'}
          </button>
          ${enCurso ? '<p class="texto-suave pequeno">Espere a que termine la impresión actual antes de reimprimir.</p>' : ''}
        </div>
      </section>
    `;

    contenedor.querySelector('#marcar-pagada')?.addEventListener('click', () => {
      const confirmado = window.confirm(`¿Marcar la comanda ${resumen.numeroDiario} como PAGADA?`);
      if (!confirmado) {
        return;
      }

      void marcarPagada();
    });

    contenedor.querySelector('#pasar-credito')?.addEventListener('click', () => {
      void abrirModalPasarCredito(resumen);
    });

    contenedor.querySelector('#agregar-productos')?.addEventListener('click', () => {
      navegar(`#/nuevo?agregarA=${encodeURIComponent(resumen.id)}`);
    });

    contenedor.querySelector('#ver-ticket')?.addEventListener('click', () => {
      void verTicketComanda();
    });

    contenedor.querySelector('#copiar-pedido')?.addEventListener('click', () => {
      void copiarANuevoPedido();
    });

    contenedor.querySelector('#reimprimir')?.addEventListener('click', () => {
      const confirmado = window.confirm(textoAdvertenciaReimpresion(resumen.estadoImpresion));
      if (!confirmado) {
        return;
      }

      void reimprimir();
    });
  }

  async function abrirModalPasarCredito(resumen: ComandaDetalle['resumen']): Promise<void> {
    try {
      const clientes = await api.creditosClientes(true);
      if (limpiado) {
        return;
      }

      if (clientes.length === 0) {
        toast('No hay clientes de crédito activos.', 'error');
        return;
      }

      cerrarModalCredito?.();

      const fondo = document.createElement('div');
      fondo.className = 'modal-fondo';
      fondo.innerHTML = `
        <div class="modal-preparacion modal-credito" role="dialog" aria-modal="true" aria-labelledby="modal-credito-titulo">
          <p class="etiqueta-superior">Cuenta corriente</p>
          <h2 id="modal-credito-titulo">Pasar a crédito</h2>
          <p class="texto-suave">Comanda #${String(resumen.numeroDiario).padStart(3, '0')} · ${formatearCordobas(resumen.totalCentavos)}</p>
          <label class="campo">
            <span>Cliente con crédito *</span>
            <select id="modal-cliente-credito">
              <option value="">Seleccione un cliente...</option>
              ${clientes.map((cliente) => `<option value="${cliente.id}">${escapeHtml(cliente.nombre)}</option>`).join('')}
            </select>
          </label>
          <div class="modal-acciones">
            <button type="button" class="boton-secundario modal-cancelar">Cancelar</button>
            <button type="button" class="boton-primario" id="modal-confirmar-credito">Confirmar</button>
          </div>
        </div>
      `;

      let cerrada = false;
      const cerrar = (): void => {
        if (cerrada) {
          return;
        }

        cerrada = true;
        if (cerrarModalCredito === cerrar) {
          cerrarModalCredito = null;
        }

        document.removeEventListener('keydown', alPresionarTecla);
        document.body.classList.remove('modal-abierto');
        fondo.remove();
      };
      const alPresionarTecla = (evento: KeyboardEvent): void => {
        if (evento.key === 'Escape') {
          evento.preventDefault();
          cerrar();
        }
      };

      cerrarModalCredito = cerrar;
      fondo.addEventListener('click', (evento) => {
        if (evento.target === fondo) {
          cerrar();
        }
      });
      fondo.querySelector<HTMLButtonElement>('.modal-cancelar')?.addEventListener('click', cerrar);
      document.addEventListener('keydown', alPresionarTecla);

      const botonConfirmar = fondo.querySelector<HTMLButtonElement>('#modal-confirmar-credito');
      botonConfirmar?.addEventListener('click', () => {
        const selector = fondo.querySelector<HTMLSelectElement>('#modal-cliente-credito');
        const clienteId = Number(selector?.value ?? 0);
        if (!clienteId) {
          toast('Seleccione un cliente de crédito.', 'error');
          selector?.focus();
          return;
        }

        if (botonConfirmar) {
          botonConfirmar.disabled = true;
        }

        void (async () => {
          try {
            const actualizada = await api.pasarComandaCredito(resumen.id, clienteId);
            if (limpiado) {
              return;
            }

            cerrar();
            comanda = actualizada;
            render();
            ajustarPoll();
            toast('Comanda pasada a crédito.');
          } catch (excepcion) {
            if (limpiado) {
              return;
            }

            if (botonConfirmar) {
              botonConfirmar.disabled = false;
            }

            toast(
              excepcion instanceof ErrorApi
                ? `${excepcion.message}${excepcion.detalle ? ` ${excepcion.detalle}` : ''}`
                : 'No se pudo pasar la comanda a crédito.',
              'error',
            );
          }
        })();
      });

      document.body.appendChild(fondo);
      document.body.classList.add('modal-abierto');
      fondo.querySelector<HTMLSelectElement>('#modal-cliente-credito')?.focus();
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      toast(
        excepcion instanceof ErrorApi ? excepcion.message : 'No se pudieron cargar los clientes de crédito.',
        'error',
      );
    }
  }

  async function verTicketComanda(): Promise<void> {
    if (!comanda) {
      return;
    }

    try {
      const vista = await api.vistaPreviaComanda(comanda.resumen.id);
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

  async function copiarANuevoPedido(): Promise<void> {
    if (!comanda) {
      return;
    }

    try {
      const productosActivos = await api.productos();
      if (limpiado) {
        return;
      }

      const cantidadPlatos = normalizarCantidadPlatos(
        comanda.cantidadPlatos ?? comanda.resumen.cantidadPlatos ?? 1,
      );
      const { lineas: lineasNuevas, omitidos } = lineasParaCopiar(
        comanda.lineas,
        productosActivos,
        cantidadPlatos,
      );

      if (omitidos.length > 0) {
        toast(
          `Productos no disponibles y omitidos: ${omitidos.join(', ')}.`,
          'error',
        );
      }

      if (lineasNuevas.length === 0) {
        toast('No hay productos activos para copiar en un nuevo pedido.', 'error');
        return;
      }

      const borrador = crearBorradorCopiado(
        comanda.resumen.tipoPedido,
        lineasNuevas,
        cantidadPlatos,
      );
      guardarBorrador(borrador);
      navegar(`#/nuevo?tipo=${comanda.resumen.tipoPedido}`);
    } catch (excepcion) {
      toast(
        excepcion instanceof ErrorApi ? excepcion.message : 'No se pudo copiar el pedido.',
        'error',
      );
    }
  }

  async function marcarPagada(): Promise<void> {
    try {
      const detalle = await api.marcarPagada(id);
      if (limpiado) {
        return;
      }

      comanda = detalle;
      render();
      toast('Comanda marcada como PAGADA.');
    } catch (excepcion) {
      toast(excepcion instanceof ErrorApi ? excepcion.message : 'No se pudo marcar como pagada.', 'error');
    }
  }

  async function reimprimir(): Promise<void> {
    try {
      const respuesta = await api.reimprimir(id);
      toast(`Reimpresión en cola (intento ${respuesta.numeroIntento ?? 'nuevo'}).`);
      await cargar(true);
    } catch (excepcion) {
      toast(excepcion instanceof ErrorApi ? excepcion.message : 'No se pudo solicitar la reimpresión.', 'error');
    }
  }

  await cargar();
  return () => {
    limpiado = true;
    cerrarModalCredito?.();
    detenerPoll();
    cerrarVistaPreviaTicket();
  };
}
