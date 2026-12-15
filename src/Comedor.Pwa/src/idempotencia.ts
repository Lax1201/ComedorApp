import type { Borrador, BorradorAdicion, LineaCarrito, TipoPedido } from './models';
import { normalizarCantidadPlatos } from './reglas';

export const CLAVE_BORRADOR = 'comedor.borrador.v1';
export const CLAVE_BORRADOR_ADICION = 'comedor.adicion.v1';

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
    cantidadPlatos: 1,
    claveIdempotencia: '',
    actualizadoEn: new Date().toISOString(),
    clienteCreditoId: null,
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
      lineas: datos.lineas
        .filter(
          (linea) =>
            linea
            && typeof linea.productoId === 'number'
            && typeof linea.cantidad === 'number'
            && typeof linea.nombre === 'string'
            && typeof linea.precioCentavos === 'number',
        )
        .map((linea) => ({
          productoId: linea.productoId,
          nombre: linea.nombre,
          precioCentavos: linea.precioCentavos,
          cantidad: linea.cantidad,
          observaciones: typeof linea.observaciones === 'string' ? linea.observaciones : '',
        })),
      observacionesGenerales:
        typeof datos.observacionesGenerales === 'string' ? datos.observacionesGenerales : '',
      cantidadPlatos: normalizarCantidadPlatos(
        typeof datos.cantidadPlatos === 'number' ? datos.cantidadPlatos : 1,
      ),
      claveIdempotencia:
        typeof datos.claveIdempotencia === 'string' ? datos.claveIdempotencia : '',
      actualizadoEn: typeof datos.actualizadoEn === 'string' ? datos.actualizadoEn : '',
      clienteCreditoId:
        typeof datos.clienteCreditoId === 'number'
        && Number.isInteger(datos.clienteCreditoId)
        && datos.clienteCreditoId > 0
          ? datos.clienteCreditoId
          : null,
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

function normalizarLineasAdicion(datos: unknown): LineaCarrito[] {
  if (!Array.isArray(datos)) {
    return [];
  }

  return datos
    .filter(
      (linea) =>
        linea
        && typeof linea.productoId === 'number'
        && typeof linea.cantidad === 'number'
        && typeof linea.nombre === 'string'
        && typeof linea.precioCentavos === 'number',
    )
    .map((linea) => ({
      productoId: linea.productoId,
      nombre: linea.nombre,
      precioCentavos: linea.precioCentavos,
      cantidad: linea.cantidad,
      observaciones: typeof linea.observaciones === 'string' ? linea.observaciones : '',
    }));
}

export function crearBorradorAdicion(comandaId: string): BorradorAdicion {
  return {
    comandaId,
    lineas: [],
    claveIdempotencia: '',
    actualizadoEn: new Date().toISOString(),
  };
}

export function asegurarClaveAdicion(borrador: BorradorAdicion): BorradorAdicion {
  if (borrador.claveIdempotencia) {
    return borrador;
  }

  return {
    ...borrador,
    claveIdempotencia: generarClave(),
    actualizadoEn: new Date().toISOString(),
  };
}

export function guardarBorradorAdicion(borrador: BorradorAdicion): void {
  try {
    almacenamiento()?.setItem(CLAVE_BORRADOR_ADICION, JSON.stringify(borrador));
  } catch {
    // Si el almacenamiento está lleno o bloqueado, la app sigue operando en memoria.
  }
}

export function leerBorradorAdicion(): BorradorAdicion | null {
  try {
    const crudo = almacenamiento()?.getItem(CLAVE_BORRADOR_ADICION);
    if (!crudo) {
      return null;
    }

    const datos = JSON.parse(crudo) as Partial<BorradorAdicion>;
    if (typeof datos.comandaId !== 'string' || !Array.isArray(datos.lineas)) {
      return null;
    }

    return {
      comandaId: datos.comandaId,
      lineas: normalizarLineasAdicion(datos.lineas),
      claveIdempotencia:
        typeof datos.claveIdempotencia === 'string' ? datos.claveIdempotencia : '',
      actualizadoEn: typeof datos.actualizadoEn === 'string' ? datos.actualizadoEn : '',
    };
  } catch {
    return null;
  }
}

export function borrarBorradorAdicion(): void {
  try {
    almacenamiento()?.removeItem(CLAVE_BORRADOR_ADICION);
  } catch {
    // Sin acción.
  }
}
