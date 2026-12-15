import { api, ErrorApi } from '../api';
import { formatearCordobas, formatearFechaHora, formatearFechaOperativa } from '../format';
import { borrarBorrador, leerBorrador } from '../idempotencia';
import type { EstadoImpresionRespuesta, ReporteDiario } from '../models';
import { navegar } from '../router';
import { escapeHtml, mostrarCargando, toast } from '../ui';

export async function renderInicio(contenedor: HTMLElement): Promise<() => void> {
  mostrarCargando(contenedor);

  let salud: Awaited<ReturnType<typeof api.salud>> | null = null;
  let impresion: EstadoImpresionRespuesta | null = null;
  let reporte: ReporteDiario | null = null;
  let error = '';

  try {
    [salud, impresion] = await Promise.all([api.salud(), api.estadoImpresion()]);
  } catch (excepcion) {
    error = excepcion instanceof ErrorApi
      ? excepcion.message
      : 'No se pudo consultar el estado del sistema.';
  }

  if (salud) {
    try {
      reporte = await api.reporteVentas(salud.fechaOperativa);
    } catch {
      reporte = null;
    }
  }

  const borrador = leerBorrador();
  const estadoImpresora = impresion?.salud.estado ?? 'Desconocida';
  const claseImpresora =
    estadoImpresora === 'Ok'
      ? 'estado-verificado'
      : estadoImpresora === 'NoEncontrada' || estadoImpresora === 'NoDisponible'
        ? 'estado-error'
        : 'estado-incierto';

  contenedor.innerHTML = `
    <section class="inicio">
      <div class="inicio-encabezado">
        <p class="etiqueta-superior">${escapeHtml(salud?.tienda ?? 'Comedor')}</p>
        <h1>¿Qué desea registrar?</h1>
        <p class="texto-suave">${salud ? `Fecha operativa ${formatearFechaOperativa(salud.fechaOperativa)}` : 'Comandas del comedor'}</p>
      </div>

      ${error ? `<div class="mensaje-error"><strong>${escapeHtml(error)}</strong><p>Puede seguir intentando; la pantalla se actualiza al volver.</p></div>` : ''}

      ${borrador && borrador.lineas.length > 0
        ? `<div class="banner-borrador">
             <div>
               <strong>Hay un pedido sin confirmar</strong>
               <p>${escapeHtml(borrador.nombreCliente || 'Sin nombre')} · ${borrador.lineas.length} línea(s)</p>
             </div>
             <div class="banner-acciones">
               <button type="button" class="boton-secundario" id="continuar-borrador">Continuar</button>
               <button type="button" class="boton-texto" id="descartar-borrador">Descartar</button>
             </div>
           </div>`
        : ''}

      <div class="acciones-principales">
        <a class="boton-acceso boton-aqui" href="#/nuevo?tipo=PARA_AQUI">
          <span class="acceso-icono" aria-hidden="true">🍽️</span>
          <span>
            <strong>Comer aquí</strong>
            <small>Registrar un pedido para consumir en el comedor</small>
          </span>
        </a>
        <a class="boton-acceso boton-llevar" href="#/nuevo?tipo=PARA_LLEVAR">
          <span class="acceso-icono" aria-hidden="true">🥡</span>
          <span>
            <strong>PARA LLEVAR</strong>
            <small>Registrar un pedido para llevar</small>
          </span>
        </a>
      </div>

      <div class="acciones-secundarias">
        <a class="boton-acceso-secundario" href="#/ordenes">
          <strong>ÓRDENES</strong>
          <small>Historial, pagos y reimpresiones</small>
        </a>
        <a class="boton-acceso-secundario" href="#/ventas">
          <strong>VENTAS DEL DÍA</strong>
          <small>Resumen e impresión del reporte</small>
        </a>
        <a class="boton-acceso-secundario" href="#/creditos">
          <strong>CRÉDITOS</strong>
          <small>Clientes, saldos y abonos</small>
        </a>
        <a class="boton-acceso-secundario" href="#/gastos">
          <strong>GASTOS</strong>
          <small>Registro de gastos del día</small>
        </a>
      </div>

      ${reporte
        ? `<div class="tarjeta-resumen-dia">
             <div>
               <span>Órdenes de hoy</span>
               <strong>${reporte.cantidadOrdenes}</strong>
             </div>
             <div>
               <span>Vendido hoy</span>
               <strong>${formatearCordobas(reporte.totalCentavos)}</strong>
             </div>
             <a class="enlace-discreto" href="#/ventas">Ver detalle</a>
           </div>`
        : ''}

      <div class="tarjeta-estado">
        <div class="fila-estado">
          <span>Servidor</span>
          <span class="badge ${salud ? 'estado-verificado' : 'estado-error'}">${salud ? 'En línea' : 'Sin conexión'}</span>
        </div>
        <div class="fila-estado">
          <span>Impresora</span>
          <span class="badge ${claseImpresora}">${escapeHtml(estadoImpresora)}</span>
        </div>
        ${impresion ? `<p class="texto-suave pequeno">${escapeHtml(impresion.salud.detalle)}</p>` : ''}
        <p class="texto-suave pequeno">${salud ? `Última consulta: ${formatearFechaHora(salud.hora)}` : 'Revise la conexión Wi-Fi de la laptop.'}</p>
      </div>

      <footer class="inicio-pie">
        <a class="enlace-discreto" href="#/admin">Administración</a>
      </footer>
    </section>
  `;

  contenedor.querySelector('#continuar-borrador')?.addEventListener('click', () => {
    if (borrador) {
      navegar(`#/nuevo?tipo=${borrador.tipo}&borrador=1`);
    }
  });

  contenedor.querySelector('#descartar-borrador')?.addEventListener('click', () => {
    borrarBorrador();
    toast('Borrador descartado.');
    void renderInicio(contenedor);
  });

  return () => {};
}
