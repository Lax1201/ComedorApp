import type { TipoPedido } from './models';

export type Ruta =
  | { nombre: 'inicio' }
  | { nombre: 'nuevo'; tipo: TipoPedido; continuarBorrador?: boolean; agregarA?: string }
  | { nombre: 'ordenes'; id?: string }
  | { nombre: 'ventas' }
  | { nombre: 'creditos'; id?: number }
  | { nombre: 'gastos' }
  | { nombre: 'admin' };

function tipoDesde(valor: string | null): TipoPedido {
  return valor === 'PARA_LLEVAR' ? 'PARA_LLEVAR' : 'PARA_AQUI';
}

export function parsearRuta(hash: string = globalThis.location?.hash ?? ''): Ruta {
  const limpio = hash.replace(/^#/, '') || '/';
  const [camino, cadenaConsulta] = limpio.split('?');
  const partes = (camino ?? '/').split('/').filter(Boolean);
  const consulta = new URLSearchParams(cadenaConsulta ?? '');

  if (partes.length === 0) {
    return { nombre: 'inicio' };
  }

  if (partes[0] === 'nuevo') {
    const agregarA = consulta.get('agregarA')?.trim();
    return {
      nombre: 'nuevo',
      tipo: tipoDesde(consulta.get('tipo')),
      continuarBorrador: consulta.get('borrador') === '1',
      ...(agregarA ? { agregarA } : {}),
    };
  }

  if (partes[0] === 'ordenes') {
    return partes[1] ? { nombre: 'ordenes', id: partes[1] } : { nombre: 'ordenes' };
  }

  if (partes[0] === 'ventas') {
    return { nombre: 'ventas' };
  }

  if (partes[0] === 'creditos') {
    const id = Number(partes[1] ?? '');
    return Number.isInteger(id) && id > 0
      ? { nombre: 'creditos', id }
      : { nombre: 'creditos' };
  }

  if (partes[0] === 'gastos') {
    return { nombre: 'gastos' };
  }

  if (partes[0] === 'admin') {
    return { nombre: 'admin' };
  }

  return { nombre: 'inicio' };
}

export function navegar(hash: string): void {
  globalThis.location.hash = hash;
}

export function alCambiarRuta(callback: () => void): () => void {
  globalThis.addEventListener('hashchange', callback);
  return () => globalThis.removeEventListener('hashchange', callback);
}
