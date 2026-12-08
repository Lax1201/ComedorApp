import type { LineaCarrito } from './models';

export function agregarLinea(
  lineas: readonly LineaCarrito[],
  nueva: LineaCarrito,
): LineaCarrito[] {
  if (nueva.cantidad <= 0) {
    return [...lineas];
  }

  const indice = lineas.findIndex(
    (linea) =>
      linea.productoId === nueva.productoId
      && linea.observaciones === nueva.observaciones
      && linea.precioCentavos === nueva.precioCentavos,
  );

  if (indice < 0) {
    return [...lineas, { ...nueva }];
  }

  return lineas.map((linea, i) =>
    i === indice ? { ...linea, cantidad: linea.cantidad + nueva.cantidad } : linea,
  );
}

export function cambiarCantidad(
  lineas: readonly LineaCarrito[],
  indice: number,
  delta: number,
): LineaCarrito[] {
  if (indice < 0 || indice >= lineas.length) {
    return [...lineas];
  }

  return lineas
    .map((linea, i) => (i === indice ? { ...linea, cantidad: linea.cantidad + delta } : linea))
    .filter((linea) => linea.cantidad > 0);
}

export function actualizarObservacion(
  lineas: readonly LineaCarrito[],
  indice: number,
  observaciones: string,
): LineaCarrito[] {
  if (indice < 0 || indice >= lineas.length) {
    return [...lineas];
  }

  return lineas.map((linea, i) =>
    i === indice ? { ...linea, observaciones: observaciones.trimStart() } : linea,
  );
}

export function quitarLinea(lineas: readonly LineaCarrito[], indice: number): LineaCarrito[] {
  return lineas.filter((_, i) => i !== indice);
}

export function calcularSubtotal(linea: LineaCarrito): number {
  return linea.precioCentavos * linea.cantidad;
}

export function calcularTotalCentavos(lineas: readonly LineaCarrito[]): number {
  return lineas.reduce((total, linea) => total + calcularSubtotal(linea), 0);
}

export function contarUnidades(lineas: readonly LineaCarrito[]): number {
  return lineas.reduce((total, linea) => total + linea.cantidad, 0);
}
