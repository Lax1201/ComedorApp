import { afterEach, describe, expect, it, vi } from 'vitest';
import { api, ErrorApi } from './api';
import type { Borrador, ComandaResumen } from './models';

function respuesta(estado: number, cuerpo: unknown): Response {
  return {
    ok: estado >= 200 && estado < 300,
    status: estado,
    json: async () => cuerpo,
  } as unknown as Response;
}

const comanda: ComandaResumen = {
  id: '11111111-1111-4111-8111-111111111111',
  fechaOperativa: '2026-12-07',
  numeroDiario: 12,
  tipoPedido: 'PARA_AQUI',
  nombreCliente: 'Peña',
  totalCentavos: 9500,
  cargoEmpaqueCentavos: 0,
  cantidadPlatos: 1,
  estadoPago: 'SIN_PAGAR',
  estadoImpresion: 'PENDIENTE',
  fechaCreacion: '2026-12-07T18:00:00Z',
  fechaPago: null,
  reutilizada: false,
};

function borrador(): Borrador {
  return {
    tipo: 'PARA_AQUI',
    nombreCliente: 'Peña',
    lineas: [
      {
        productoId: 7,
        nombre: 'Gallopinto',
        precioCentavos: 3500,
        cantidad: 2,
        observaciones: 'sin sal',
      },
    ],
    observacionesGenerales: 'servir rápido',
    cantidadPlatos: 1,
    claveIdempotencia: 'clave-prueba',
    actualizadoEn: '2026-12-07T18:00:00Z',
  };
}

describe('api', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('envía el pedido con Idempotency-Key y el cuerpo correcto', async () => {
    const fetchMock = vi.fn().mockResolvedValue(respuesta(201, comanda));
    vi.stubGlobal('fetch', fetchMock);

    const resultado = await api.crearComanda(borrador(), 'clave-prueba');

    expect(resultado.numeroDiario).toBe(12);
    expect(fetchMock).toHaveBeenCalledTimes(1);

    const llamada = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(llamada[0]).toBe('/api/comandas');
    expect(llamada[1].method).toBe('POST');

    const cabeceras = new Headers(llamada[1].headers);
    expect(cabeceras.get('Idempotency-Key')).toBe('clave-prueba');
    expect(cabeceras.get('Content-Type')).toBe('application/json');

    const cuerpo = JSON.parse(String(llamada[1].body));
    expect(cuerpo).toMatchObject({
      tipoPedido: 'PARA_AQUI',
      nombreCliente: 'Peña',
      observacionesGenerales: 'servir rápido',
      cantidadPlatos: 1,
      lineas: [{ productoId: 7, cantidad: 2, observaciones: 'sin sal' }],
      claveIdempotencia: 'clave-prueba',
    });
  });

  it('envía una adición con Idempotency-Key y líneas normalizadas', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      respuesta(201, {
        id: '44444444-4444-4444-8444-444444444444',
        comandaId: comanda.id,
        numeroRonda: 2,
        subtotalCentavos: 1500,
        trabajoImpresionId: '55555555-5555-4555-8555-555555555555',
        comanda: { ...comanda, totalCentavos: 11000 },
        reutilizada: false,
      }),
    );
    vi.stubGlobal('fetch', fetchMock);

    const lineas = [
      {
        productoId: 7,
        nombre: 'Café',
        precioCentavos: 1500,
        cantidad: 1,
        observaciones: ' Revuelto ',
      },
    ];
    const resultado = await api.crearAdicion(comanda.id, lineas, 'clave-adicion');

    expect(resultado.numeroRonda).toBe(2);
    expect(fetchMock).toHaveBeenCalledTimes(1);
    const llamada = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(llamada[0]).toBe(`/api/comandas/${comanda.id}/adiciones`);
    expect(llamada[1].method).toBe('POST');
    const cabeceras = new Headers(llamada[1].headers);
    expect(cabeceras.get('Idempotency-Key')).toBe('clave-adicion');
    const cuerpo = JSON.parse(String(llamada[1].body));
    expect(cuerpo).toEqual({
      claveIdempotencia: 'clave-adicion',
      lineas: [{ productoId: 7, cantidad: 1, observaciones: 'Revuelto' }],
    });
  });

  it('convierte ProblemDetails en ErrorApi con estado y detalle', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(
        respuesta(409, {
          title: 'Conflicto de idempotencia',
          detail: 'La clave ya fue usada con datos distintos.',
        }),
      ),
    );

    await expect(api.comanda('abc')).rejects.toMatchObject({
      name: 'ErrorApi',
      estado: 409,
      message: 'Conflicto de idempotencia',
      detalle: 'La clave ya fue usada con datos distintos.',
    });
  });

  it('informa un error de red con estado cero', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('failed to fetch')));

    try {
      await api.salud();
      throw new Error('Debió lanzar ErrorApi.');
    } catch (excepcion) {
      expect(excepcion).toBeInstanceOf(ErrorApi);
      expect((excepcion as ErrorApi).estado).toBe(0);
      expect((excepcion as ErrorApi).message).toContain('Sin conexión');
    }
  });

  it('sube una imagen de producto como body binario con token y content-type', async () => {
    const producto = {
      id: 7,
      categoriaId: 1,
      categoriaNombre: 'Bebidas',
      nombre: 'Café',
      unidad: 'taza',
      precioCentavos: 1500,
      activo: true,
      orden: 10,
      opcionesPreparacion: [],
      imagenUrl: '/media/productos/0123456789abcdef0123456789abcdef.png',
    };
    const fetchMock = vi.fn().mockResolvedValue(respuesta(200, producto));
    vi.stubGlobal('fetch', fetchMock);
    const archivo = new File([new Uint8Array([0x89, 0x50, 0x4e, 0x47])], 'foto.png', {
      type: 'image/png',
    });

    const resultado = await api.adminSubirImagenProducto('token-admin', 7, archivo);

    expect(resultado.imagenUrl).toBe(producto.imagenUrl);
    const llamada = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(llamada[0]).toBe('/api/admin/productos/7/imagen');
    expect(llamada[1].method).toBe('POST');
    expect(llamada[1].body).toBe(archivo);
    const cabeceras = new Headers(llamada[1].headers);
    expect(cabeceras.get('Content-Type')).toBe('image/png');
    expect(cabeceras.get('X-Comedor-Token')).toBe('token-admin');
  });

  it('quita la imagen de un producto con DELETE autenticado', async () => {
    const producto = {
      id: 7,
      categoriaId: 1,
      categoriaNombre: 'Bebidas',
      nombre: 'Café',
      unidad: 'taza',
      precioCentavos: 1500,
      activo: true,
      orden: 10,
      opcionesPreparacion: [],
      imagenUrl: null,
    };
    const fetchMock = vi.fn().mockResolvedValue(respuesta(200, producto));
    vi.stubGlobal('fetch', fetchMock);

    const resultado = await api.adminEliminarImagenProducto('token-admin', 7);

    expect(resultado.imagenUrl).toBeNull();
    const llamada = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(llamada[0]).toBe('/api/admin/productos/7/imagen');
    expect(llamada[1].method).toBe('DELETE');
    const cabeceras = new Headers(llamada[1].headers);
    expect(cabeceras.get('X-Comedor-Token')).toBe('token-admin');
  });

  it('consulta la comanda y el reporte con los parámetros esperados', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(respuesta(200, { resumen: comanda, lineas: [], trabajos: [] }))
      .mockResolvedValueOnce(
        respuesta(200, {
          fechaOperativa: '2026-12-07',
          cantidadOrdenes: 1,
          totalCentavos: 9500,
          productos: [],
        }),
      );
    vi.stubGlobal('fetch', fetchMock);

    await api.comanda(comanda.id);
    await api.reporteVentas('2026-12-07');

    const primera = fetchMock.mock.calls[0] as unknown as [string];
    const segunda = fetchMock.mock.calls[1] as unknown as [string];
    expect(primera[0]).toBe(`/api/comandas/${comanda.id}`);
    expect(segunda[0]).toBe('/api/reportes/ventas-diarias?fecha=2026-12-07');
  });
});
