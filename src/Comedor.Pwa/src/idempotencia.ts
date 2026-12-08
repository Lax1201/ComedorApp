import type { Borrador, TipoPedido } from './models';

export const CLAVE_BORRADOR = 'comedor.borrador.v1';

function almacenamiento(): Storage | null {
  try {
    return globalThis.localStorage ?? null;
  } catch {
    return null;
  }
}

export function generarClave(): string {
  const cripto = globalThis.crypto;
  if (cripto && typeof cripto.randomUUID === 'function') {
    return cripto.randomUUID();
  }

  const bytes = new Uint8Array(16);
  if (cripto && typeof cripto.getRandomValues === 'function') {
    cripto.getRandomValues(bytes);
  } else {
    for (let i = 0; i < bytes.length; i++) {
      bytes[i] = Math.floor(Math.random() * 256);
    }
  }

  bytes[6] = ((bytes[6] ?? 0) & 0x0f) | 0x40;
  bytes[8] = ((bytes[8] ?? 0) & 0x3f) | 0x80;
  const hex = Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

export function crearBorrador(tipo: TipoPedido): Borrador {
  return {
    tipo,
    nombreCliente: '',
    lineas: [],
    observacionesGenerales: '',
    claveIdempotencia: '',
    actualizadoEn: new Date().toISOString(),
  };
}

export function asegurarClave(borrador: Borrador): Borrador {
  if (borrador.claveIdempotencia) {
    return borrador;
  }

  return {
    ...borrador,
    claveIdempotencia: generarClave(),
    actualizadoEn: new Date().toISOString(),
  };
}

export function guardarBorrador(borrador: Borrador): void {
  try {
    almacenamiento()?.setItem(CLAVE_BORRADOR, JSON.stringify(borrador));
  } catch {
    // Si el almacenamiento está lleno o bloqueado, la app sigue operando en memoria.
  }
}

export function leerBorrador(): Borrador | null {
  try {
    const crudo = almacenamiento()?.getItem(CLAVE_BORRADOR);
    if (!crudo) {
      return null;
    }

    const datos = JSON.parse(crudo) as Partial<Borrador>;
    if (
      (datos.tipo !== 'PARA_AQUI' && datos.tipo !== 'PARA_LLEVAR')
      || !Array.isArray(datos.lineas)
      || typeof datos.nombreCliente !== 'string'
    ) {
      return null;
    }

    return {
      tipo: datos.tipo,
      nombreCliente: datos.nombreCliente,
      lineas: datos.lineas.filter(
        (linea) =>
          linea
          && typeof linea.productoId === 'number'
          && typeof linea.cantidad === 'number'
          && typeof linea.nombre === 'string'
          && typeof linea.precioCentavos === 'number',
      ),
      observacionesGenerales:
        typeof datos.observacionesGenerales === 'string' ? datos.observacionesGenerales : '',
      claveIdempotencia:
        typeof datos.claveIdempotencia === 'string' ? datos.claveIdempotencia : '',
      actualizadoEn: typeof datos.actualizadoEn === 'string' ? datos.actualizadoEn : '',
    };
  } catch {
    return null;
  }
}

export function borrarBorrador(): void {
  try {
    almacenamiento()?.removeItem(CLAVE_BORRADOR);
  } catch {
    // Sin acción.
  }
}
