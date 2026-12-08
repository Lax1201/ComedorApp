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
      lineas: [{ productoId: 7, cantidad: 2, observaciones: 'sin sal' }],
      claveIdempotencia: 'clave-prueba',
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
