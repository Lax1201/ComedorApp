import { api, ErrorApi } from '../api';
import { formatearCordobas, formatearFechaOperativa } from '../format';
import type { ReporteDiario } from '../models';
import { escapeHtml, mostrarCargando, toast } from '../ui';
import {
  cerrarVistaPreviaTicket,
  mostrarVistaPreviaTicket,
} from '../vistaPreviaTicket';

export async function renderVentas(contenedor: HTMLElement): Promise<() => void> {
  mostrarCargando(contenedor, 'Cargando reporte…');
  document.title = 'Ventas del día — Comedor';

  let fechaHoy = fechaLocalHoy();
  try {
    const salud = await api.salud();
    fechaHoy = salud.fechaOperativa;
  } catch {
    // Se usa la fecha local como respaldo.
  }

  let fecha = fechaHoy;
  let reporte: ReporteDiario | null = null;
  let limpiado = false;
  let cargando = false;
  let imprimiendo = false;

  const cargar = async (): Promise<void> => {
    if (limpiado) {
      return;
    }

    cargando = true;
    render();
    try {
      const datos = await api.reporteVentas(fecha);
      if (limpiado) {
        return;
      }

      reporte = datos;
      cargando = false;
      render();
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      cargando = false;
      const mensaje = excepcion instanceof ErrorApi
        ? excepcion.message
        : 'No se pudo cargar el reporte.';
      contenedor.innerHTML = `
        <section class="pagina-simple">
          <a class="boton-volver" href="#/" aria-label="Volver">←</a>
          <h1>Ventas del día</h1>
          <div class="mensaje-error">
            <strong>${escapeHtml(mensaje)}</strong>
            ${excepcion instanceof ErrorApi && excepcion.detalle ? `<p>${escapeHtml(excepcion.detalle)}</p>` : ''}
            <button type="button" class="boton-primario" id="reintentar-ventas">Reintentar</button>
          </div>
        </section>
      `;
      contenedor.querySelector('#reintentar-ventas')?.addEventListener('click', () => {
        void cargar();
      });
    }
  };

  function render(): void {
    if (limpiado) {
      return;
    }

    const productosHtml = reporte && reporte.productos.length > 0
      ? `<div class="tabla-reporte">
           <div class="tabla-cabecera">
             <span>Producto</span>
             <span>Cant.</span>
             <span>P. unitario</span>
             <span>Subtotal</span>
           </div>
           ${reporte.productos.map((linea) => `
             <div class="tabla-fila">
               <span>${escapeHtml(linea.nombreProducto)}</span>
               <span>${linea.cantidad}</span>
               <span>${formatearCordobas(linea.precioUnitarioCentavos)}</span>
               <strong>${formatearCordobas(linea.subtotalCentavos)}</strong>
             </div>
           `).join('')}
         </div>`
      : '<p class="texto-suave">No hay ventas registradas para esta fecha.</p>';

    const creditoGenerado = reporte?.totalCreditoGeneradoCentavos ?? 0;
    const abonosCredito = reporte?.totalAbonosCreditoCentavos ?? 0;
    const gastosReporte = reporte?.gastos ?? [];
    const totalGastos = reporte?.totalGastosCentavos ?? 0;
    const netoReporte = reporte?.netoCentavos ?? ((reporte?.totalCentavos ?? 0) - totalGastos);
    const gastosHtml = gastosReporte.length > 0
      ? `<div class="tabla-reporte tabla-gastos">
           <div class="tabla-cabecera">
             <span>Gastos del día</span>
             <span>Monto</span>
           </div>
           ${gastosReporte.map((gasto) => `
             <div class="tabla-fila tabla-fila-gasto">
               <span>${escapeHtml(gasto.concepto)}</span>
               <strong>${formatearCordobas(gasto.montoCentavos)}</strong>
             </div>
           `).join('')}
           <div class="tabla-fila tabla-fila-gasto tabla-fila-total">
             <strong>Total gastos</strong>
             <strong>${formatearCordobas(totalGastos)}</strong>
           </div>
         </div>`
      : '<p class="texto-suave">Sin gastos registrados para esta fecha.</p>';

    contenedor.innerHTML = `
      <section class="pagina-ventas">
        <div class="barra-pagina">
          <a class="boton-volver" href="#/" aria-label="Volver">←</a>
          <div>
            <p class="etiqueta-superior">Reporte diario</p>
            <h1>Ventas del día</h1>
          </div>
        </div>

        <div class="barra-filtros barra-filtros-ventas">
          <label class="grupo-filtro">
            <span>Fecha operativa</span>
            <input type="date" id="fecha-ventas" value="${escapeHtml(fecha)}" />
          </label>
          <div class="fila-botones">
            <button type="button" class="boton-secundario" id="hoy-ventas">Hoy</button>
            <button type="button" class="boton-secundario" id="actualizar-ventas">Actualizar</button>
          </div>
        </div>

        <div id="contenido-ventas">
          ${cargando
            ? '<p class="cargando">Calculando reporte…</p>'
            : `
              <div class="tarjetas-resumen">
                <div class="tarjeta-resumen">
                  <span>Total vendido</span>
                  <strong>${formatearCordobas(reporte?.totalCentavos ?? 0)}</strong>
                </div>
                <div class="tarjeta-resumen">
                  <span>Órdenes</span>
                  <strong>${reporte?.cantidadOrdenes ?? 0}</strong>
                </div>
                ${creditoGenerado > 0
                  ? `<div class="tarjeta-resumen">
                       <span>Vendido a crédito</span>
                       <strong>${formatearCordobas(creditoGenerado)}</strong>
                     </div>`
                  : ''}
                ${abonosCredito > 0
                  ? `<div class="tarjeta-resumen">
                       <span>Abonos cobrados hoy</span>
                       <strong>${formatearCordobas(abonosCredito)}</strong>
                     </div>`
                  : ''}
                <div class="tarjeta-resumen">
                  <span>Gastos del día</span>
                  <strong>${formatearCordobas(totalGastos)}</strong>
                </div>
                <div class="tarjeta-resumen">
                  <span>Neto (Ventas - Gastos)</span>
                  <strong>${formatearCordobas(netoReporte)}</strong>
                </div>
              </div>

              <p class="texto-suave pequeno">Fecha: ${formatearFechaOperativa(fecha)}</p>

              ${productosHtml}

              ${gastosHtml}

              <button type="button" class="boton-secundario boton-ancho" id="ver-ticket-reporte">
                Ver ticket del reporte
              </button>
              <button type="button" class="boton-primario boton-ancho" id="imprimir-reporte" ${imprimiendo ? 'disabled' : ''}>
                ${imprimiendo ? 'Solicitando impresión…' : 'Imprimir reporte'}
              </button>
              <p class="texto-suave pequeno centrado">
                La impresión es manual. El reporte se envía a la térmica; verifique el ticket físico antes de darlo por impreso.
              </p>
            `}
        </div>
      </section>
    `;

    conectar();
  }

  function conectar(): void {
    const entradaFecha = contenedor.querySelector<HTMLInputElement>('#fecha-ventas');
    entradaFecha?.addEventListener('change', () => {
      fecha = entradaFecha.value || fechaHoy;
      reporte = null;
      void cargar();
    });

    contenedor.querySelector('#hoy-ventas')?.addEventListener('click', () => {
      fecha = fechaHoy;
      reporte = null;
      void cargar();
    });

    contenedor.querySelector('#actualizar-ventas')?.addEventListener('click', () => {
      void cargar();
    });

    contenedor.querySelector('#ver-ticket-reporte')?.addEventListener('click', () => {
      void verTicketReporte();
    });

    contenedor.querySelector('#imprimir-reporte')?.addEventListener('click', () => {
      void imprimir();
    });
  }

  async function verTicketReporte(): Promise<void> {
    try {
      const vista = await api.vistaPreviaReporte(fecha);
      if (limpiado) {
        return;
      }

      mostrarVistaPreviaTicket(vista.titulo, vista.texto);
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      toast(
        excepcion instanceof ErrorApi ? excepcion.message : 'No se pudo mostrar el ticket del reporte.',
        'error',
      );
    }
  }

  async function imprimir(): Promise<void> {
    if (imprimiendo) {
      return;
    }

    const confirmado = window.confirm(
      `¿Enviar el reporte de ventas del ${formatearFechaOperativa(fecha)} a la impresora?`,
    );
    if (!confirmado) {
      return;
    }

    imprimiendo = true;
    render();
    try {
      const respuesta = await api.imprimirReporte(fecha);
      if (limpiado) {
        return;
      }

      imprimiendo = false;
      render();
      toast(`Reporte en cola (trabajo ${respuesta.idTrabajo.slice(0, 8)}…).`);
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      imprimiendo = false;
      render();
      toast(
        excepcion instanceof ErrorApi
          ? excepcion.message
          : 'No se pudo solicitar la impresión del reporte.',
        'error',
      );
    }
  }

  await cargar();

  return () => {
    limpiado = true;
    cerrarVistaPreviaTicket();
  };
}

function fechaLocalHoy(): string {
  const fecha = new Date();
  const anio = fecha.getFullYear();
  const mes = String(fecha.getMonth() + 1).padStart(2, '0');
  const dia = String(fecha.getDate()).padStart(2, '0');
  return `${anio}-${mes}-${dia}`;
}
