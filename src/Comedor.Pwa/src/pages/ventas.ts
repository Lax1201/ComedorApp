export async function renderVentas(contenedor: HTMLElement): Promise<() => void> {
  contenedor.innerHTML = `
    <section class="pagina-simple">
      <a class="boton-volver" href="#/" aria-label="Volver">←</a>
      <h1>Ventas del día</h1>
      <p class="texto-suave">El reporte diario estará disponible en la siguiente entrega de esta fase.</p>
    </section>
  `;

  return () => {};
}
