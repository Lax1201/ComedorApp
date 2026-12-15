import { agregarLinea } from './cart';
import { generarClave } from './idempotencia';
import type {
  Borrador,
  LineaCarrito,
  LineaComanda,
  Producto,
  TipoPedido,
} from './models';
import { normalizarCantidadPlatos } from './reglas';

export function crearBorradorCopiado(
  tipo: TipoPedido,
  lineas: readonly LineaCarrito[],
  cantidadPlatos: number,
): Borrador {
  return {
    tipo,
    nombreCliente: '',
    lineas: lineas.map((linea) => ({ ...linea })),
    observacionesGenerales: '',
    cantidadPlatos: normalizarCantidadPlatos(cantidadPlatos),
    claveIdempotencia: generarClave(),
    actualizadoEn: new Date().toISOString(),
  };
}

export function lineasParaCopiar(
  lineas: readonly LineaComanda[],
  productosActivos: readonly Producto[],
  cantidadPlatos: number,
): { lineas: LineaCarrito[]; omitidos: string[] } {
  const platos = normalizarCantidadPlatos(cantidadPlatos);
  const activos = new Map(productosActivos.map((producto) => [producto.id, producto]));
  let resultado: LineaCarrito[] = [];
  const omitidos: string[] = [];

  for (const linea of lineas) {
    const producto = activos.get(linea.productoId);
    if (!producto) {
      omitidos.push(linea.nombreProducto);
      continue;
    }

    const cantidadBase = Math.max(1, Math.round(linea.cantidad / platos));
    resultado = agregarLinea(resultado, {
      productoId: producto.id,
      nombre: producto.nombre,
      precioCentavos: producto.precioCentavos,
      cantidad: cantidadBase,
      observaciones: linea.observaciones ?? '',
    });
  }

  return { lineas: resultado, omitidos };
}
