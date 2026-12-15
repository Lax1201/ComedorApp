import { api, ErrorApi } from '../api';
import { formatearCordobas, formatearFechaHora, formatearFechaOperativa } from '../format';
import { generarClave } from '../idempotencia';
import type { GastoMiscelaneo, GastosDia } from '../models';
import { escapeHtml, mostrarCargando, toast } from '../ui';

function fechaLocalHoy(): string {
  const fecha = new Date();
  const anio = fecha.getFullYear();
  const mes = String(fecha.getMonth() + 1).padStart(2, '0');
  const dia = String(fecha.getDate()).padStart(2, '0');
  return `${anio}-${mes}-${dia}`;
}

function formatearHora(iso: string): string {
  const fecha = new Date(iso);
  if (Number.isNaN(fecha.getTime())) {
    return '--:--';
  }

  return fecha.toLocaleTimeString('es-NI', {
    hour: '2-digit',
    minute: '2-digit',
  });
}

function parsearMonto(valor: string): number | null {
  const normalizado = valor.replace(',', '.').trim();
  if (!/^\d+(\.\d{1,2})?$/.test(normalizado)) {
    return null;
  }

  return Math.round(Number(normalizado) * 100);
}

export async function renderGastos(contenedor: HTMLElement): Promise<() => void> {
  mostrarCargando(contenedor, 'Cargando gastos…');
  document.title = 'Gastos — Comedor';

  let fechaHoy = fechaLocalHoy();
  try {
    const salud = await api.salud();
    fechaHoy = salud.fechaOperativa;
  } catch {
    // Se usa la fecha local como respaldo.
  }

  let fecha = fechaHoy;
  let limpiado = false;
  let datos: GastosDia | null = null;
  let enviando = false;
  let clavePendiente = '';
  let conceptoPendiente = '';
  let montoPendiente = 0;
  let cerrarModalPin: (() => void) | null = null;
  let errorCarga = '';

  const cargar = async (): Promise<void> => {
    try {
      const resultado = await api.gastosDia(fecha);
      if (limpiado) {
        return;
      }

      datos = resultado;
      errorCarga = '';
      render();
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      errorCarga = excepcion instanceof ErrorApi
        ? excepcion.message
        : 'No se pudieron cargar los gastos del día.';
      renderError();
    }
  };

  function renderError(): void {
    if (limpiado) {
      return;
    }

    contenedor.innerHTML = `
      <section class="pagina-simple pagina-gastos">
        <div class="barra-pagina">
          <a class="boton-volver" href="#/" aria-label="Volver al inicio">←</a>
          <div>
            <p class="etiqueta-superior">Salidas de efectivo</p>
            <h1>Gastos</h1>
          </div>
        </div>
        <div class="mensaje-error">
          <strong>${escapeHtml(errorCarga || 'No se pudieron cargar los gastos.')}</strong>
          <button type="button" class="boton-primario" id="reintentar-gastos">Reintentar</button>
        </div>
      </section>
    `;
    contenedor.querySelector('#reintentar-gastos')?.addEventListener('click', () => {
      void cargar();
    });
  }

  function render(): void {
    if (limpiado || !datos) {
      return;
    }

    const gastos = datos.gastos;
    const lista = gastos.length === 0
      ? '<p class="texto-suave">No hay gastos registrados para esta fecha.</p>'
      : gastos.map((gasto) => `
          <article class="gasto-item ${gasto.anulado ? 'gasto-item-anulado' : ''}">
            <div>
              <strong>${escapeHtml(gasto.concepto)}</strong>
              <p class="texto-suave pequeno">
                ${formatearHora(gasto.fechaCreacion)}
                ${gasto.anulado
                  ? ` · <span class="badge estado-error">ANULADO</span>
                     ${gasto.fechaAnulacion ? ` ${formatearFechaHora(gasto.fechaAnulacion)}` : ''}
                     ${gasto.motivoAnulacion ? ` · ${escapeHtml(gasto.motivoAnulacion)}` : ''}`
                  : ''}
              </p>
              ${!gasto.anulado
                ? `<button type="button" class="boton-texto" data-anular-gasto="${gasto.id}">Anular (PIN)</button>`
                : ''}
            </div>
            <strong class="gasto-item-monto">${formatearCordobas(gasto.montoCentavos)}</strong>
          </article>
        `).join('');

    const chips = datos.conceptosFrecuentes.length === 0
      ? ''
      : `<div class="fila-chips">
           ${datos.conceptosFrecuentes.map((concepto) => `
             <button type="button" class="chip" data-concepto-gasto="${escapeHtml(concepto)}">
               ${escapeHtml(concepto)}
             </button>
           `).join('')}
         </div>`;

    contenedor.innerHTML = `
      <section class="pagina-simple pagina-gastos">
        <div class="barra-pagina">
          <a class="boton-volver" href="#/" aria-label="Volver al inicio">←</a>
          <div>
            <p class="etiqueta-superior">Salidas de efectivo</p>
            <h1>Gastos</h1>
          </div>
        </div>

        <div class="barra-filtros barra-filtros-gastos">
          <label class="grupo-filtro">
            <span>Fecha operativa</span>
            <input type="date" id="fecha-gastos" value="${escapeHtml(fecha)}" />
          </label>
          <button type="button" class="boton-secundario" id="hoy-gastos">Hoy</button>
          <button type="button" class="boton-secundario" id="actualizar-gastos">Actualizar</button>
        </div>

        <form id="form-gasto" class="formulario-admin form-gasto">
          <h2>Registrar gasto</h2>
          <label class="campo-admin">
            <span>Concepto *</span>
            <input
              id="gasto-concepto"
              name="concepto"
              maxlength="150"
              placeholder="Ej. Hielo, Gas, Verduras"
              required
            />
          </label>
          ${chips}
          <label class="campo-admin">
            <span>Monto (C$) *</span>
            <input
              id="gasto-monto"
              name="monto"
              inputmode="decimal"
              placeholder="0.00"
              required
            />
          </label>
          <button type="submit" class="boton-primario" ${enviando ? 'disabled' : ''}>
            ${enviando ? 'Registrando…' : 'Registrar gasto'}
          </button>
        </form>

        <div class="tarjetas-resumen">
          <div class="tarjeta-resumen">
            <span>Total de gastos del día</span>
            <strong>${formatearCordobas(datos.totalGastosCentavos)}</strong>
          </div>
          <div class="tarjeta-resumen">
            <span>Movimientos</span>
            <strong>${gastos.length}</strong>
          </div>
        </div>

        <p class="texto-suave pequeno">Fecha: ${formatearFechaOperativa(datos.fechaOperativa)}</p>

        <div class="gastos-lista">${lista}</div>
      </section>
    `;

    conectar();
  }

  function conectar(): void {
    const entradaFecha = contenedor.querySelector<HTMLInputElement>('#fecha-gastos');
    entradaFecha?.addEventListener('change', () => {
      fecha = entradaFecha.value || fechaHoy;
      void cargar();
    });

    contenedor.querySelector('#hoy-gastos')?.addEventListener('click', () => {
      fecha = fechaHoy;
      void cargar();
    });

    contenedor.querySelector('#actualizar-gastos')?.addEventListener('click', () => {
      void cargar();
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-concepto-gasto]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const entrada = contenedor.querySelector<HTMLInputElement>('#gasto-concepto');
        if (entrada) {
          entrada.value = boton.dataset.conceptoGasto ?? '';
          entrada.focus();
        }
      });
    });

    contenedor.querySelector<HTMLFormElement>('#form-gasto')?.addEventListener('submit', (evento) => {
      evento.preventDefault();
      void registrarGasto();
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-anular-gasto]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const gastoId = boton.dataset.anularGasto ?? '';
        const gasto = datos?.gastos.find((item) => item.id === gastoId);
        if (gasto) {
          abrirModalAnular(gasto);
        }
      });
    });
  }

  async function registrarGasto(): Promise<void> {
    if (enviando) {
      return;
    }

    const concepto = (contenedor.querySelector<HTMLInputElement>('#gasto-concepto')?.value ?? '').trim();
    const monto = parsearMonto(contenedor.querySelector<HTMLInputElement>('#gasto-monto')?.value ?? '');
    if (!concepto) {
      toast('Escriba el concepto del gasto.', 'error');
      return;
    }

    if (concepto.length > 150) {
      toast('El concepto no puede superar 150 caracteres.', 'error');
      return;
    }

    if (monto === null || monto <= 0) {
      toast('Escriba un monto válido, por ejemplo 15.00.', 'error');
      return;
    }

    if (!clavePendiente || conceptoPendiente !== concepto || montoPendiente !== monto) {
      clavePendiente = generarClave();
      conceptoPendiente = concepto;
      montoPendiente = monto;
    }

    enviando = true;
    const boton = contenedor.querySelector<HTMLButtonElement>('#form-gasto button[type="submit"]');
    if (boton) {
      boton.disabled = true;
      boton.textContent = 'Registrando…';
    }

    try {
      await api.crearGasto(
        { concepto, montoCentavos: monto, claveIdempotencia: clavePendiente },
        clavePendiente,
      );
      if (limpiado) {
        return;
      }

      clavePendiente = '';
      conceptoPendiente = '';
      montoPendiente = 0;
      enviando = false;
      await cargar();
      if (!limpiado) {
        toast('Gasto registrado.');
      }
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      enviando = false;
      if (boton) {
        boton.disabled = false;
        boton.textContent = 'Registrar gasto';
      }

      toast(
        excepcion instanceof ErrorApi
          ? `${excepcion.message}${excepcion.detalle ? ` ${excepcion.detalle}` : ''}`
          : 'No se pudo registrar el gasto. Intente de nuevo; se usará la misma clave.',
        'error',
      );
    }
  }

  function abrirModalAnular(gasto: GastoMiscelaneo): void {
    cerrarModalPin?.();

    const fondo = document.createElement('div');
    fondo.className = 'modal-fondo';
    fondo.innerHTML = `
      <div class="modal-preparacion modal-pin" role="dialog" aria-modal="true" aria-labelledby="modal-anular-gasto-titulo">
        <p class="etiqueta-superior">Autorización administrativa</p>
        <h2 id="modal-anular-gasto-titulo">Anular gasto</h2>
        <p class="texto-suave">${escapeHtml(gasto.concepto)} · ${formatearCordobas(gasto.montoCentavos)}</p>
        <label class="campo">
          <span>PIN administrativo *</span>
          <input id="modal-pin-gasto" type="password" inputmode="numeric" maxlength="12" autocomplete="off" required />
        </label>
        <label class="campo">
          <span>Motivo (opcional)</span>
          <input id="modal-motivo-gasto" type="text" maxlength="200" />
        </label>
        <div class="modal-acciones">
          <button type="button" class="boton-secundario modal-cancelar">Cancelar</button>
          <button type="button" class="boton-primario" id="modal-confirmar-anular-gasto">Anular gasto</button>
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

    const confirmar = fondo.querySelector<HTMLButtonElement>('#modal-confirmar-anular-gasto');
    confirmar?.addEventListener('click', () => {
      const pin = fondo.querySelector<HTMLInputElement>('#modal-pin-gasto')?.value.trim() ?? '';
      const motivo = fondo.querySelector<HTMLInputElement>('#modal-motivo-gasto')?.value.trim() ?? '';
      if (!pin) {
        toast('Escriba el PIN administrativo.', 'error');
        fondo.querySelector<HTMLInputElement>('#modal-pin-gasto')?.focus();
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
          await api.adminAnularGasto(token, gasto.id, motivo);
          if (limpiado) {
            return;
          }

          const actualizado = await api.gastosDia(fecha);
          if (limpiado) {
            return;
          }

          datos = actualizado;
          cerrar();
          render();
          toast('Gasto anulado.');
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
              : 'No se pudo anular el gasto.',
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
    fondo.querySelector<HTMLInputElement>('#modal-pin-gasto')?.focus();
  }

  await cargar();

  return () => {
    limpiado = true;
    cerrarModalPin?.();
  };
}
