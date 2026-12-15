import { claseImpresion, etiquetaImpresion, etiquetaPago } from './format';

export function escapeHtml(valor: unknown): string {
  return String(valor)
    .replaceAll('&', '&amp;')
    .replaceAll('<', '&lt;')
    .replaceAll('>', '&gt;')
    .replaceAll('"', '&quot;')
    .replaceAll("'", '&#039;');
}

export function qs<T extends Element>(selector: string, raiz: ParentNode = document): T {
  const elemento = raiz.querySelector<T>(selector);
  if (!elemento) {
    throw new Error(`No se encontró el elemento ${selector}.`);
  }

  return elemento;
}

export function badgeImpresion(estado: string): string {
  return `<span class="badge ${claseImpresion(estado)}">${escapeHtml(etiquetaImpresion(estado))}</span>`;
}

export function badgePago(estado: string): string {
  const clase = estado === 'PAGADA'
    ? 'estado-verificado'
    : estado === 'A_CREDITO'
      ? 'estado-credito'
      : 'estado-sin-pagar';
  return `<span class="badge ${clase}">${escapeHtml(etiquetaPago(estado))}</span>`;
}

let temporizadorToast: number | undefined;

export function toast(mensaje: string, tipo: 'ok' | 'error' = 'ok'): void {
  let contenedor = document.querySelector<HTMLDivElement>('#toast');
  if (!contenedor) {
    contenedor = document.createElement('div');
    contenedor.id = 'toast';
    contenedor.className = 'toast-contenedor';
    document.body.append(contenedor);
  }

  const aviso = document.createElement('div');
  aviso.className = `toast ${tipo === 'error' ? 'toast-error' : 'toast-ok'}`;
  aviso.textContent = mensaje;
  contenedor.append(aviso);

  if (temporizadorToast !== undefined) {
    window.clearTimeout(temporizadorToast);
  }

  temporizadorToast = window.setTimeout(() => {
    aviso.classList.add('toast-saliendo');
    window.setTimeout(() => aviso.remove(), 250);
  }, 3500);
}

export function mostrarError(contenedor: HTMLElement, mensaje: string, detalle?: string): void {
  contenedor.innerHTML = `
    <div class="mensaje-error">
      <strong>${escapeHtml(mensaje)}</strong>
      ${detalle ? `<p>${escapeHtml(detalle)}</p>` : ''}
    </div>
  `;
}

export function mostrarCargando(contenedor: HTMLElement, mensaje = 'Cargando…'): void {
  contenedor.innerHTML = `<p class="cargando">${escapeHtml(mensaje)}</p>`;
}
