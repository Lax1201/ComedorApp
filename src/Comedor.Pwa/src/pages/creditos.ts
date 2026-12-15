import { api, ErrorApi } from '../api';
import { formatearCordobas, formatearFechaHora, formatearFechaOperativa } from '../format';
import { generarClave } from '../idempotencia';
import type {
  AbonoCredito,
  ClienteCreditoDetalle,
} from '../models';
import type { Ruta } from '../router';
import { badgePago, escapeHtml, mostrarCargando, toast } from '../ui';

export async function renderCreditos(
  contenedor: HTMLElement,
  ruta: Extract<Ruta, { nombre: 'creditos' }>,
): Promise<() => void> {
  if (ruta.id) {
    return renderDetalle(contenedor, ruta.id);
  }

  return renderLista(contenedor);
}

function parsearMonto(valor: string): number | null {
  const normalizado = valor.replace(',', '.').trim();
  if (!/^\d+(\.\d{1,2})?$/.test(normalizado)) {
    return null;
  }

  return Math.round(Number(normalizado) * 100);
}

async function renderLista(contenedor: HTMLElement): Promise<() => void> {
  mostrarCargando(contenedor, 'Cargando créditos…');
  document.title = 'Créditos — Comedor';

  let limpiado = false;

  try {
    const clientes = await api.creditosClientes();
    if (limpiado) {
      return () => {};
    }

    const filas = clientes.map((cliente) => `
      <a class="tarjeta-credito" href="#/creditos/${cliente.id}">
        <div class="tarjeta-credito-cabecera">
          <strong>${escapeHtml(cliente.nombre)}</strong>
          <span class="badge ${cliente.activo ? 'estado-verificado' : 'estado-pendiente'}">${cliente.activo ? 'Activo' : 'Inactivo'}</span>
        </div>
        <p class="tarjeta-credito-saldo ${cliente.saldoPendienteCentavos > 0 ? 'saldo-pendiente' : ''}">
          ${formatearCordobas(cliente.saldoPendienteCentavos)}
        </p>
        <p class="texto-suave pequeno">
          ${cliente.ordenesPendientes} orden(es) pendiente(s)
          ${cliente.ultimaActividad ? ` · Última actividad ${formatearFechaHora(cliente.ultimaActividad)}` : ''}
        </p>
      </a>
    `).join('');

    contenedor.innerHTML = `
      <section class="pagina-simple pagina-creditos">
        <div class="barra-pagina">
          <a class="boton-volver" href="#/" aria-label="Volver al inicio">←</a>
          <div>
            <p class="etiqueta-superior">Cuentas corrientes</p>
            <h1>Créditos</h1>
          </div>
        </div>
        <p class="texto-suave pequeno">Clientes autorizados y saldo pendiente actual.</p>
        <div class="lista-creditos">
          ${filas || '<p class="texto-suave">No hay clientes con crédito registrados.</p>'}
        </div>
      </section>
    `;
  } catch (excepcion) {
    if (limpiado) {
      return () => {};
    }

    const mensaje = excepcion instanceof ErrorApi ? excepcion.message : 'No se pudieron cargar los créditos.';
    contenedor.innerHTML = `
      <section class="pagina-simple pagina-creditos">
        <div class="barra-pagina">
          <a class="boton-volver" href="#/" aria-label="Volver al inicio">←</a>
          <div>
            <p class="etiqueta-superior">Cuentas corrientes</p>
            <h1>Créditos</h1>
          </div>
        </div>
        <div class="mensaje-error">
          <strong>${escapeHtml(mensaje)}</strong>
          <button type="button" class="boton-primario" id="reintentar-creditos">Reintentar</button>
        </div>
      </section>
    `;
    contenedor.querySelector('#reintentar-creditos')?.addEventListener('click', () => {
      void renderLista(contenedor);
    });
  }

  return () => {
    limpiado = true;
  };
}

interface MovimientoCredito {
  fecha: string;
  tipo: 'cargo' | 'abono';
  comandaId?: string;
  numeroDiario?: number;
  estadoPago?: string;
  montoCentavos: number;
  abono?: AbonoCredito;
}

async function renderDetalle(contenedor: HTMLElement, id: number): Promise<() => void> {
  mostrarCargando(contenedor, 'Cargando cuenta de crédito…');
  document.title = 'Cuenta de crédito — Comedor';

  let limpiado = false;
  let detalle: ClienteCreditoDetalle | null = null;
  let enviandoAbono = false;
  let clavePendiente = '';
  let montoPendiente = 0;
  let notaPendiente = '';
  let cerrarModalPin: (() => void) | null = null;

  const cargar = async (): Promise<void> => {
    try {
      const datos = await api.creditoCliente(id);
      if (limpiado) {
        return;
      }

      detalle = datos;
      render();
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      const mensaje = excepcion instanceof ErrorApi ? excepcion.message : 'No se pudo cargar la cuenta de crédito.';
      contenedor.innerHTML = `
        <section class="pagina-simple pagina-creditos">
          <div class="barra-pagina">
            <a class="boton-volver" href="#/creditos" aria-label="Volver a créditos">←</a>
            <div>
              <p class="etiqueta-superior">Cuentas corrientes</p>
              <h1>Créditos</h1>
            </div>
          </div>
          <div class="mensaje-error">
            <strong>${escapeHtml(mensaje)}</strong>
            <a class="boton-secundario" href="#/creditos">Volver a Créditos</a>
          </div>
        </section>
      `;
    }
  };

  function render(): void {
    if (!detalle || limpiado) {
      return;
    }

    const cliente = detalle.cliente;
    const saldo = cliente.saldoPendienteCentavos;
    const movimientos: MovimientoCredito[] = [
      ...detalle.comandas.map((comanda) => ({
        fecha: comanda.fechaCreacion,
        tipo: 'cargo' as const,
        comandaId: comanda.id,
        numeroDiario: comanda.numeroDiario,
        estadoPago: comanda.estadoPago,
        montoCentavos: comanda.totalCentavos,
      })),
      ...detalle.abonos.map((abono) => ({
        fecha: abono.fechaCreacion,
        tipo: 'abono' as const,
        montoCentavos: abono.montoCentavos,
        abono,
      })),
    ].sort((a, b) => new Date(a.fecha).getTime() - new Date(b.fecha).getTime());

    const historial = movimientos.length === 0
      ? '<p class="texto-suave">Sin movimientos registrados.</p>'
      : movimientos.map((movimiento) => {
          if (movimiento.tipo === 'cargo') {
            return `
              <article class="movimiento-credito">
                <div>
                  <a href="#/ordenes/${encodeURIComponent(movimiento.comandaId ?? '')}">
                    <strong>Cargo · Comanda #${String(movimiento.numeroDiario ?? 0).padStart(3, '0')}</strong>
                  </a>
                  <p class="texto-suave pequeno">${formatearFechaHora(movimiento.fecha)} ${badgePago(movimiento.estadoPago ?? '')}</p>
                </div>
                <strong>${formatearCordobas(movimiento.montoCentavos)}</strong>
              </article>
            `;
          }

          const abono = movimiento.abono!;
          return `
            <article class="movimiento-credito ${abono.anulado ? 'movimiento-anulado' : ''}">
              <div>
                <strong>Abono</strong>
                <p class="texto-suave pequeno">
                  ${formatearFechaHora(abono.fechaCreacion)}
                  ${abono.nota ? ` · ${escapeHtml(abono.nota)}` : ''}
                </p>
                ${abono.anulado
                  ? `<p class="texto-error pequeno">
                       Anulado ${abono.fechaAnulacion ? formatearFechaHora(abono.fechaAnulacion) : ''}
                       ${abono.motivoAnulacion ? ` · ${escapeHtml(abono.motivoAnulacion)}` : ''}
                     </p>`
                  : `<button type="button" class="boton-texto" data-anular-abono="${abono.id}">Anular (PIN)</button>`}
              </div>
              <strong>${formatearCordobas(abono.montoCentavos)}</strong>
            </article>
          `;
        }).join('');

    contenedor.innerHTML = `
      <section class="pagina-simple pagina-creditos">
        <div class="barra-pagina">
          <a class="boton-volver" href="#/creditos" aria-label="Volver a créditos">←</a>
          <div>
            <p class="etiqueta-superior">Cuenta corriente</p>
            <h1>${escapeHtml(cliente.nombre)}</h1>
          </div>
        </div>

        <div class="ficha-orden">
          <div class="fila-estado">
            <span>Estado</span>
            <span class="badge ${cliente.activo ? 'estado-verificado' : 'estado-pendiente'}">${cliente.activo ? 'Activo' : 'Inactivo'}</span>
          </div>
          ${cliente.nota ? `<p class="texto-suave pequeno">${escapeHtml(cliente.nota)}</p>` : ''}
          <div class="fila-estado total-detalle">
            <span>Saldo pendiente</span>
            <strong>${formatearCordobas(saldo)}</strong>
          </div>
          <p class="texto-suave pequeno">
            Cargos: ${formatearCordobas(detalle.totalCargosCentavos)}
            · Abonos vigentes: ${formatearCordobas(detalle.totalAbonosVigentesCentavos)}
            · ${cliente.ordenesPendientes} orden(es) pendiente(s)
          </p>
        </div>

        <div class="acciones-credito">
          ${saldo > 0
            ? `<button type="button" class="boton-primario" id="liquidar-todo" ${enviandoAbono ? 'disabled' : ''}>Liquidar todo</button>
               <form id="form-abono" class="formulario-admin form-abono">
                 <h2>Registrar abono</h2>
                 <div class="fila-campos">
                   <label class="campo-admin">
                     <span>Monto (C$)</span>
                     <input id="abono-monto" name="monto" inputmode="decimal" placeholder="0.00" required />
                   </label>
                   <label class="campo-admin">
                     <span>Nota (opcional)</span>
                     <input id="abono-nota" name="nota" maxlength="200" />
                   </label>
                 </div>
                 <button type="submit" class="boton-secundario" ${enviandoAbono ? 'disabled' : ''}>Registrar abono</button>
               </form>`
            : '<p class="aviso">Sin saldo pendiente.</p>'}
          <button type="button" class="boton-secundario" id="imprimir-comprobante">
            Imprimir comprobante
          </button>
          <p class="texto-suave pequeno">La impresión del comprobante es manual y opcional; nunca se imprime automáticamente.</p>
        </div>

        <section class="bloque">
          <h2>Historial de movimientos</h2>
          <div class="historial-credito">${historial}</div>
        </section>
      </section>
    `;

    conectar();
  }

  function conectar(): void {
    contenedor.querySelector('#liquidar-todo')?.addEventListener('click', () => {
      if (!detalle || enviandoAbono || detalle.cliente.saldoPendienteCentavos <= 0) {
        return;
      }

      const monto = detalle.cliente.saldoPendienteCentavos;
      const confirmado = window.confirm(
        `¿Registrar un abono de ${formatearCordobas(monto)} para liquidar el saldo de ${detalle.cliente.nombre}?`,
      );
      if (!confirmado) {
        return;
      }

      void registrarAbono(monto, 'Liquidación total');
    });

    contenedor.querySelector<HTMLFormElement>('#form-abono')?.addEventListener('submit', (evento) => {
      evento.preventDefault();
      if (!detalle || enviandoAbono) {
        return;
      }

      const monto = parsearMonto(contenedor.querySelector<HTMLInputElement>('#abono-monto')?.value ?? '');
      const nota = (contenedor.querySelector<HTMLInputElement>('#abono-nota')?.value ?? '').trim();
      if (monto === null || monto <= 0) {
        toast('Escriba un monto de abono válido.', 'error');
        return;
      }

      if (monto > detalle.cliente.saldoPendienteCentavos) {
        toast('El abono no puede superar el saldo pendiente.', 'error');
        return;
      }

      const confirmado = window.confirm(
        `¿Registrar un abono de ${formatearCordobas(monto)} para ${detalle.cliente.nombre}?`,
      );
      if (!confirmado) {
        return;
      }

      void registrarAbono(monto, nota);
    });

    contenedor.querySelector('#imprimir-comprobante')?.addEventListener('click', () => {
      void imprimirComprobante();
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-anular-abono]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const abonoId = boton.dataset.anularAbono ?? '';
        if (abonoId) {
          abrirModalAnular(abonoId);
        }
      });
    });
  }

  async function registrarAbono(montoCentavos: number, nota: string): Promise<void> {
    if (enviandoAbono) {
      return;
    }

    if (!clavePendiente || montoPendiente !== montoCentavos || notaPendiente !== nota) {
      clavePendiente = generarClave();
      montoPendiente = montoCentavos;
      notaPendiente = nota;
    }

    enviandoAbono = true;
    actualizarBotones();
    try {
      const respuesta = await api.registrarAbono(
        id,
        { montoCentavos, nota, claveIdempotencia: clavePendiente },
        clavePendiente,
      );
      if (limpiado) {
        return;
      }

      clavePendiente = '';
      montoPendiente = 0;
      notaPendiente = '';
      detalle = respuesta.cliente;
      enviandoAbono = false;
      render();
      toast(respuesta.reutilizada ? 'El abono ya estaba registrado; se recuperó sin duplicar.' : 'Abono registrado.');
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      enviandoAbono = false;
      actualizarBotones();
      toast(
        excepcion instanceof ErrorApi
          ? `${excepcion.message}${excepcion.detalle ? ` ${excepcion.detalle}` : ''}`
          : 'No se pudo registrar el abono. Intente de nuevo; se usará la misma clave.',
        'error',
      );
    }
  }

  function actualizarBotones(): void {
    contenedor.querySelectorAll<HTMLButtonElement>('#liquidar-todo, #form-abono button').forEach((boton) => {
      boton.disabled = enviandoAbono;
    });
  }

  async function imprimirComprobante(): Promise<void> {
    try {
      await api.imprimirComprobanteCredito(id);
      if (limpiado) {
        return;
      }

      toast('Comprobante de crédito en cola de impresión (manual).');
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      toast(
        excepcion instanceof ErrorApi ? excepcion.message : 'No se pudo encolar el comprobante.',
        'error',
      );
    }
  }

  function abrirModalAnular(abonoId: string): void {
    if (!detalle) {
      return;
    }

    const abono = detalle.abonos.find((item) => item.id === abonoId);
    if (!abono) {
      return;
    }

    cerrarModalPin?.();

    const fondo = document.createElement('div');
    fondo.className = 'modal-fondo';
    fondo.innerHTML = `
      <div class="modal-preparacion modal-pin" role="dialog" aria-modal="true" aria-labelledby="modal-anular-titulo">
        <p class="etiqueta-superior">Autorización administrativa</p>
        <h2 id="modal-anular-titulo">Anular abono</h2>
        <p class="texto-suave">Abono de ${formatearCordobas(abono.montoCentavos)} del ${formatearFechaOperativa(abono.fechaOperativa)}.</p>
        <label class="campo">
          <span>PIN administrativo *</span>
          <input id="modal-pin-anulacion" type="password" inputmode="numeric" maxlength="12" autocomplete="off" required />
        </label>
        <label class="campo">
          <span>Motivo (opcional)</span>
          <input id="modal-motivo-anulacion" type="text" maxlength="200" />
        </label>
        <div class="modal-acciones">
          <button type="button" class="boton-secundario modal-cancelar">Cancelar</button>
          <button type="button" class="boton-primario" id="modal-confirmar-anulacion">Anular abono</button>
        </div>
      </div>
    `;

    let cerrada = false;
    const cerrar = (): void => {
      if (cerrada) {
        return;
      }

      cerrada = true;
      if (cerrarModalPin === cerrar) {
        cerrarModalPin = null;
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

    cerrarModalPin = cerrar;
    fondo.addEventListener('click', (evento) => {
      if (evento.target === fondo) {
        cerrar();
      }
    });
    fondo.querySelector<HTMLButtonElement>('.modal-cancelar')?.addEventListener('click', cerrar);
    document.addEventListener('keydown', alPresionarTecla);

    const confirmar = fondo.querySelector<HTMLButtonElement>('#modal-confirmar-anulacion');
    confirmar?.addEventListener('click', () => {
      const pin = fondo.querySelector<HTMLInputElement>('#modal-pin-anulacion')?.value.trim() ?? '';
      const motivo = fondo.querySelector<HTMLInputElement>('#modal-motivo-anulacion')?.value.trim() ?? '';
      if (!pin) {
        toast('Escriba el PIN administrativo.', 'error');
        fondo.querySelector<HTMLInputElement>('#modal-pin-anulacion')?.focus();
        return;
      }

      if (confirmar) {
        confirmar.disabled = true;
      }

      void (async () => {
        let token: string | null = null;
        try {
          const login = await api.adminLogin(pin);
          token = login.token;
          const respuesta = await api.adminAnularAbono(token, abonoId, motivo);
          if (limpiado) {
            return;
          }

          detalle = respuesta.cliente;
          cerrar();
          render();
          toast('Abono anulado; saldo y estados recalculados.');
        } catch (excepcion) {
          if (limpiado) {
            return;
          }

          if (confirmar) {
            confirmar.disabled = false;
          }

          toast(
            excepcion instanceof ErrorApi
              ? `${excepcion.message}${excepcion.detalle ? ` ${excepcion.detalle}` : ''}`
              : 'No se pudo anular el abono.',
            'error',
          );
        } finally {
          if (token) {
            try {
              await api.adminLogout(token);
            } catch {
              // La sesión administrativa expira sola.
            }
          }
        }
      })();
    });

    document.body.appendChild(fondo);
    document.body.classList.add('modal-abierto');
    fondo.querySelector<HTMLInputElement>('#modal-pin-anulacion')?.focus();
  }

  await cargar();

  return () => {
    limpiado = true;
    cerrarModalPin?.();
  };
}
