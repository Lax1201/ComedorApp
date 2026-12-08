import { describe, expect, it } from 'vitest';
import {
  actualizarObservacion,
  agregarLinea,
  calcularSubtotal,
  calcularTotalCentavos,
  cambiarCantidad,
  contarUnidades,
  quitarLinea,
} from './cart';
import type { LineaCarrito } from './models';

function linea(parcial: Partial<LineaCarrito> = {}): LineaCarrito {
  return {
    productoId: 1,
    nombre: 'Gallopinto',
    precioCentavos: 3500,
    cantidad: 1,
    observaciones: '',
    ...parcial,
  };
}

describe('carrito', () => {
  it('agrega un producto nuevo al carrito', () => {
    const resultado = agregarLinea([], linea());

    expect(resultado).toHaveLength(1);
    expect(resultado[0]?.cantidad).toBe(1);
    expect(calcularTotalCentavos(resultado)).toBe(3500);
  });

  it('incrementa la cantidad si el producto y la observación coinciden', () => {
    const resultado = agregarLinea([linea()], linea({ cantidad: 2 }));

    expect(resultado).toHaveLength(1);
    expect(resultado[0]?.cantidad).toBe(3);
    expect(calcularTotalCentavos(resultado)).toBe(10500);
  });

  it('separa líneas si cambia la observación', () => {
    const resultado = agregarLinea([linea()], linea({ observaciones: 'sin sal' }));

    expect(resultado).toHaveLength(2);
    expect(contarUnidades(resultado)).toBe(2);
  });

  it('permite agregar componentes de un plato rápido como líneas', () => {
    let carrito: LineaCarrito[] = [];
    carrito = agregarLinea(carrito, linea({ productoId: 1, nombre: 'Pan', precioCentavos: 500, cantidad: 2 }));
    carrito = agregarLinea(carrito, linea({ productoId: 2, nombre: 'Café', precioCentavos: 1500 }));

    expect(carrito).toHaveLength(2);
    expect(calcularTotalCentavos(carrito)).toBe(2500);
  });

  it('cambia cantidades y elimina la línea al llegar a cero', () => {
    const aumentado = cambiarCantidad([linea()], 0, 2);
    expect(aumentado[0]?.cantidad).toBe(3);

    const eliminado = cambiarCantidad([linea()], 0, -1);
    expect(eliminado).toHaveLength(0);
  });

  it('calcula subtotales, total y unidades', () => {
    const carrito = [
      linea({ cantidad: 2 }),
      linea({ productoId: 2, nombre: 'Café', precioCentavos: 1500, cantidad: 1 }),
    ];

    expect(calcularSubtotal(carrito[0]!)).toBe(7000);
    expect(calcularTotalCentavos(carrito)).toBe(8500);
    expect(contarUnidades(carrito)).toBe(3);
  });

  it('actualiza observaciones y quita líneas por índice', () => {
    const conObservacion = actualizarObservacion([linea()], 0, 'sin mantequilla');
    expect(conObservacion[0]?.observaciones).toBe('sin mantequilla');

    const sinLinea = quitarLinea(conObservacion, 0);
    expect(sinLinea).toHaveLength(0);
  });
});
