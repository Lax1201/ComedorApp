import type { Ruta } from '../router';

export async function renderOrdenes(
  contenedor: HTMLElement,
  _ruta: Extract<Ruta, { nombre: 'ordenes' }>,
): Promise<() => void> {
  contenedor.innerHTML = `
    <section class="pagina-simple">
      <a class="boton-volver" href="#/" aria-label="Volver">←</a>
      <h1>Órdenes</h1>
      <p class="texto-suave">La consulta de órdenes estará disponible en la siguiente entrega de esta fase.</p>
    </section>
  `;

  return () => {};
}
