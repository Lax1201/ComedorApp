export async function renderAdmin(contenedor: HTMLElement): Promise<() => void> {
  contenedor.innerHTML = `
    <section class="pagina-simple">
      <a class="boton-volver" href="#/" aria-label="Volver">←</a>
      <h1>Administración</h1>
      <p class="texto-suave">La administración con PIN estará disponible en la siguiente entrega de esta fase.</p>
    </section>
  `;

  return () => {};
}
