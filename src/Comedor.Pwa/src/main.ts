import './styles.css';
import { registerSW } from 'virtual:pwa-register';
import { api } from './api';
import { formatearFechaOperativa } from './format';
import { alCambiarRuta, parsearRuta, type Ruta } from './router';
import { qs } from './ui';
import { renderInicio } from './pages/inicio';
import { renderNuevo } from './pages/nuevo';
import { renderOrdenes } from './pages/ordenes';
import { renderVentas } from './pages/ventas';
import { renderCreditos } from './pages/creditos';
import { renderGastos } from './pages/gastos';
import { renderAdmin } from './pages/admin';

registerSW({ immediate: true });

document.body.innerHTML = `
  <div class="contenedor-app">
    <header class="barra-superior">
      <a href="#/" class="marca" id="marca">Comedor</a>
      <div class="indicadores" aria-live="polite">
        <span id="indicador-conexion" class="indicador indicador-neutro">Conectando…</span>
        <span id="indicador-impresora" class="indicador indicador-neutro">Impresora…</span>
      </div>
    </header>
    <main id="vista" class="vista">
      <p class="cargando">Cargando…</p>
    </main>
  </div>
`;

const vista = qs<HTMLElement>('#vista');
const marca = qs<HTMLElement>('#marca');
const indicadorConexion = qs<HTMLElement>('#indicador-conexion');
const indicadorImpresora = qs<HTMLElement>('#indicador-impresora');

function pintarIndicador(elemento: HTMLElement, texto: string, clase: string): void {
  elemento.textContent = texto;
  elemento.className = `indicador ${clase}`;
}

async function actualizarIndicadores(): Promise<void> {
  if (!navigator.onLine) {
    pintarIndicador(indicadorConexion, 'Sin conexión', 'indicador-error');
    pintarIndicador(indicadorImpresora, 'Impresora sin datos', 'indicador-neutro');
    return;
  }

  try {
    const [salud, impresion] = await Promise.all([api.salud(), api.estadoImpresion()]);
    marca.textContent = salud.tienda || 'Comedor';
    document.title = `${salud.tienda || 'Comedor'} — Comandas ${formatearFechaOperativa(salud.fechaOperativa)}`;
    pintarIndicador(indicadorConexion, 'En línea', 'indicador-ok');

    const estado = impresion.salud.estado;
    if (estado === 'Ok') {
      pintarIndicador(indicadorImpresora, 'Impresora OK', 'indicador-ok');
    } else if (estado === 'NoEncontrada' || estado === 'NoDisponible') {
      pintarIndicador(indicadorImpresora, 'Impresora no disponible', 'indicador-error');
    } else {
      pintarIndicador(indicadorImpresora, `Impresora: ${estado}`, 'indicador-aviso');
    }
  } catch {
    pintarIndicador(indicadorConexion, 'Sin conexión', 'indicador-error');
    pintarIndicador(indicadorImpresora, 'Impresora sin datos', 'indicador-neutro');
  }
}

let generacion = 0;
let limpiarActual: (() => void) | undefined;

async function renderizarRuta(): Promise<void> {
  const miGeneracion = ++generacion;
  limpiarActual?.();
  limpiarActual = undefined;

  const ruta: Ruta = parsearRuta();
  document.body.classList.toggle('ruta-pedido', ruta.nombre === 'nuevo');
  document.body.classList.toggle('ruta-admin', ruta.nombre === 'admin');
  vista.innerHTML = '<p class="cargando">Cargando…</p>';
  window.scrollTo({ top: 0 });

  let limpiar: (() => void) | undefined;
  try {
    switch (ruta.nombre) {
      case 'inicio':
        limpiar = await renderInicio(vista);
        break;
      case 'nuevo':
        limpiar = await renderNuevo(vista, ruta);
        break;
      case 'ordenes':
        limpiar = await renderOrdenes(vista, ruta);
        break;
      case 'ventas':
        limpiar = await renderVentas(vista);
        break;
      case 'creditos':
        limpiar = await renderCreditos(vista, ruta);
        break;
      case 'gastos':
        limpiar = await renderGastos(vista);
        break;
      case 'admin':
        limpiar = await renderAdmin(vista);
        break;
      default:
        limpiar = await renderInicio(vista);
    }
  } catch (excepcion) {
    vista.innerHTML = `
      <div class="mensaje-error">
        <strong>No se pudo abrir la pantalla.</strong>
        <p>${excepcion instanceof Error ? excepcion.message : 'Error inesperado.'}</p>
        <a class="boton-primario" href="#/">Volver al inicio</a>
      </div>
    `;
    limpiar = () => {};
  }

  if (miGeneracion !== generacion) {
    limpiar?.();
    return;
  }

  limpiarActual = limpiar;
}

alCambiarRuta(() => {
  void renderizarRuta();
});

window.addEventListener('online', () => {
  void actualizarIndicadores();
});
window.addEventListener('offline', () => {
  void actualizarIndicadores();
});

void actualizarIndicadores();
window.setInterval(() => {
  void actualizarIndicadores();
}, 15000);

void renderizarRuta();
