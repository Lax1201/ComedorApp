import { describe, expect, it } from 'vitest';
import { crearBorradorCopiado, lineasParaCopiar } from './copia';
import type { LineaCarrito, LineaComanda, Producto } from './models';

describe('copia de pedidos', () => {
  it('crea un borrador con nombre vacío, líneas base, platos y nueva clave de idempotencia', () => {
    const lineas: LineaCarrito[] = [
      {
        productoId: 1,
        nombre: 'Producto A',
        precioCentavos: 1000,
        cantidad: 2,
        observaciones: 'Revuelto',
      },
    ];

    const primero = crearBorradorCopiado('PARA_LLEVAR', lineas, 3);
    const segundo = crearBorradorCopiado('PARA_LLEVAR', lineas, 3);

    expect(primero).toMatchObject({
      tipo: 'PARA_LLEVAR',
      nombreCliente: '',
      cantidadPlatos: 3,
      observacionesGenerales: '',
    });
    expect(primero.lineas).toEqual(lineas);
    expect(primero.lineas[0]).not.toBe(lineas[0]);
    expect(primero.claveIdempotencia).toBeTruthy();
    expect(segundo.claveIdempotencia).not.toBe(primero.claveIdempotencia);
    expect(crearBorradorCopiado('PARA_AQUI', lineas, 99).cantidadPlatos).toBe(50);
  });

  it('divide cantidades reales entre platos, conserva preparación y omite productos inactivos', () => {
    const activos: Producto[] = [
      {
        id: 1,
        categoriaId: 1,
        categoriaNombre: 'Comidas',
        nombre: 'Producto A',
        unidad: 'unidad',
        precioCentavos: 1100,
        activo: true,
        orden: 1,
        opcionesPreparacion: ['Revuelto'],
      },
      {
        id: 2,
        categoriaId: 1,
        categoriaNombre: 'Comidas',
        nombre: 'Producto B',
        unidad: 'unidad',
        precioCentavos: 1200,
        activo: true,
        orden: 2,
        opcionesPreparacion: [],
      },
    ];
    const lineas: LineaComanda[] = [
      {
        id: 1,
        productoId: 1,
        nombreProducto: 'Producto A',
        cantidad: 6,
        precioUnitarioCentavos: 1000,
        subtotalCentavos: 6000,
        observaciones: 'Revuelto',
        numeroRonda: 1,
      },
      {
        id: 2,
        productoId: 2,
        nombreProducto: 'Producto B',
        cantidad: 3,
        precioUnitarioCentavos: 1200,
        subtotalCentavos: 3600,
        observaciones: null,
        numeroRonda: 1,
      },
      {
        id: 3,
        productoId: 3,
        nombreProducto: 'Producto C',
        cantidad: 3,
        precioUnitarioCentavos: 500,
        subtotalCentavos: 1500,
        observaciones: null,
        numeroRonda: 1,
      },
    ];

    const resultado = lineasParaCopiar(lineas, activos, 3);

    expect(resultado.omitidos).toEqual(['Producto C']);
    expect(resultado.lineas).toEqual([
      {
        productoId: 1,
        nombre: 'Producto A',
        precioCentavos: 1100,
        cantidad: 2,
        observaciones: 'Revuelto',
      },
      {
        productoId: 2,
        nombre: 'Producto B',
        precioCentavos: 1200,
        cantidad: 1,
        observaciones: '',
      },
    ]);
  });
});
