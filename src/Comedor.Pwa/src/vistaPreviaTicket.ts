import { escapeHtml } from './ui';

let cerrarActivo: (() => void) | null = null;

export function cerrarVistaPreviaTicket(): void {
  cerrarActivo?.();
}

export function mostrarVistaPreviaTicket(titulo: string, texto: string): void {
  cerrarActivo?.();

  const fondo = document.createElement('div');
  fondo.className = 'modal-fondo';
  fondo.innerHTML = `
    <div class="modal-preparacion modal-ticket" role="dialog" aria-modal="true" aria-labelledby="ticket-preview-titulo">
      <p class="etiqueta-superior">Vista previa</p>
      <h2 id="ticket-preview-titulo">${escapeHtml(titulo)}</h2>
      <p class="texto-suave pequeno">Este ticket no se envió a la impresora.</p>
      <pre class="ticket-preview">${escapeHtml(texto)}</pre>
      <button type="button" class="boton-secundario modal-cancelar">Cerrar</button>
    </div>
  `;

  let cerrada = false;
  const cerrar = (): void => {
    if (cerrada) {
      return;
    }

    cerrada = true;
    if (cerrarActivo === cerrar) {
      cerrarActivo = null;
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

  cerrarActivo = cerrar;
  fondo.addEventListener('click', (evento) => {
    if (evento.target === fondo) {
      cerrar();
    }
  });
  fondo.querySelector<HTMLButtonElement>('.modal-cancelar')?.addEventListener('click', cerrar);
  document.addEventListener('keydown', alPresionarTecla);

  document.body.appendChild(fondo);
  document.body.classList.add('modal-abierto');
  fondo.querySelector<HTMLButtonElement>('.modal-cancelar')?.focus();
}
