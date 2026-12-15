import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { leerBorrador } from '../idempotencia';
import type { ComandaDetalle } from '../models';
import { renderOrdenes } from './ordenes';

function respuesta(estado: number, cuerpo: unknown): Response {
  return {
    ok: estado >= 200 && estado < 300,
    status: estado,
    json: async () => cuerpo,
  } as unknown as Response;
}

async function esperar(condicion: () => boolean, maximoMs = 2000): Promise<void> {
  const inicio = Date.now();
  while (!condicion()) {
    if (Date.now() - inicio > maximoMs) {
      throw new Error('La condición no se cumplió a tiempo.');
    }

    await new Promise((resolver) => setTimeout(resolver, 10));
  }
}

function reiniciarUbicacion(): void {
  try {
    window.history.replaceState(null, '', '/');
  } catch {
    // El entorno de prueba puede no permitir cambiar la URL.
  }
}

describe('detalle de orden', () => {
  beforeEach(() => {
    localStorage.clear();
    document.body.innerHTML = '';
    reiniciarUbicacion();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    document.body.innerHTML = '';
    reiniciarUbicacion();
  });

  it('muestra el empaque debajo de los productos, antes del total, y el badge rojo sin pagar', async () => {
    const detalle: ComandaDetalle = {
      resumen: {
        id: '11111111-1111-4111-8111-111111111111',
        fechaOperativa: '2026-12-08',
        numeroDiario: 4,
        tipoPedido: 'PARA_LLEVAR',
        nombreCliente: 'Ana',
        totalCentavos: 3000,
        cargoEmpaqueCentavos: 500,
        cantidadPlatos: 1,
        estadoPago: 'SIN_PAGAR',
        estadoImpresion: 'VERIFICADO',
        fechaCreacion: '2026-12-08T18:00:00Z',
        fechaPago: null,
        reutilizada: false,
      },
      lineas: [
        {
          id: 1,
          productoId: 10,
          nombreProducto: 'Producto A',
          cantidad: 2,
          precioUnitarioCentavos: 1250,
          subtotalCentavos: 2500,
          observaciones: null,
          numeroRonda: 1,
        },
      ],
      trabajos: [],
      cantidadPlatos: 1,
    };

    const fetchMock = vi.fn(async (entrada: RequestInfo | URL) => {
      const url = String(entrada);
      if (url === `/api/comandas/${detalle.resumen.id}`) {
        return respuesta(200, detalle);
      }

      throw new Error(`URL inesperada en la prueba: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderOrdenes(contenedor, {
      nombre: 'ordenes',
      id: detalle.resumen.id,
    });

    try {
      const empaque = contenedor.querySelector('.linea-orden-empaque');
      expect(empaque?.textContent?.replace(/\s+/g, ' ').trim()).toBe('Empaque para llevar — C$ 5.00');

      const seccionProductos = contenedor.querySelector('.bloque');
      const html = seccionProductos?.innerHTML ?? '';
      const posicionEmpaque = html.indexOf('Empaque para llevar');
      const posicionTotal = html.indexOf('total-detalle');
      expect(posicionEmpaque).toBeGreaterThanOrEqual(0);
      expect(posicionTotal).toBeGreaterThan(posicionEmpaque);
      expect(seccionProductos?.querySelector('.total-detalle')?.textContent).toContain('C$ 30.00');

      expect(contenedor.querySelector('.fila-badges .estado-sin-pagar')?.textContent).toBe('SIN PAGAR');

      const agregar = contenedor.querySelector<HTMLButtonElement>('#agregar-productos');
      expect(agregar).not.toBeNull();
      agregar!.click();
      expect(window.location.hash).toBe(`#/nuevo?agregarA=${detalle.resumen.id}`);
    } finally {
      limpiar();
    }
  });

  it('muestra platos iguales y permite copiar sólo productos activos a un nuevo pedido', async () => {
    const detalle: ComandaDetalle = {
      resumen: {
        id: '33333333-3333-4333-8333-333333333333',
        fechaOperativa: '2026-12-08',
        numeroDiario: 5,
        tipoPedido: 'PARA_LLEVAR',
        nombreCliente: 'Ana',
        totalCentavos: 9000,
        cargoEmpaqueCentavos: 1500,
        cantidadPlatos: 3,
        estadoPago: 'SIN_PAGAR',
        estadoImpresion: 'VERIFICADO',
        fechaCreacion: '2026-12-08T18:00:00Z',
        fechaPago: null,
        reutilizada: false,
      },
      lineas: [
        {
          id: 1,
          productoId: 10,
          nombreProducto: 'Producto A',
          cantidad: 6,
          precioUnitarioCentavos: 1000,
          subtotalCentavos: 6000,
          observaciones: 'Revuelto',
          numeroRonda: 1,
        },
        {
          id: 2,
          productoId: 11,
          nombreProducto: 'Producto B',
          cantidad: 3,
          precioUnitarioCentavos: 500,
          subtotalCentavos: 1500,
          observaciones: null,
          numeroRonda: 1,
        },
      ],
      trabajos: [],
      cantidadPlatos: 3,
    };
    const productoActivo = {
      id: 10,
      categoriaId: 1,
      categoriaNombre: 'Comidas',
      nombre: 'Producto A',
      unidad: 'unidad',
      precioCentavos: 1000,
      activo: true,
      orden: 1,
      opcionesPreparacion: ['Revuelto'],
    };

    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL) => {
        const url = String(entrada);
        if (url === `/api/comandas/${detalle.resumen.id}`) {
          return respuesta(200, detalle);
        }
        if (url === '/api/productos') {
          return respuesta(200, [productoActivo]);
        }
        if (url === `/api/impresion/comanda/${detalle.resumen.id}/vista-previa`) {
          return respuesta(200, {
            comandaId: detalle.resumen.id,
            titulo: 'Comanda 005 · Ana',
            texto: 'COMANDA 005\n*** 3 PLATOS IGUALES ***\nTOTAL C$ 90.00',
          });
        }

        throw new Error(`URL inesperada en la prueba: ${url}`);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderOrdenes(contenedor, {
      nombre: 'ordenes',
      id: detalle.resumen.id,
    });

    try {
      expect(contenedor.textContent).toContain('Cantidad de platos');
      expect(contenedor.textContent).toContain('3 platos iguales');
      expect(contenedor.querySelector('#agregar-productos')).toBeNull();
      expect(contenedor.querySelector('.linea-orden-empaque')?.textContent?.replace(/\s+/g, ' ').trim())
        .toBe('Empaque para llevar (3 × C$ 5.00) — C$ 15.00');
      expect(contenedor.querySelector('.lineas-orden')?.textContent).toContain('6 × Producto A');

      contenedor.querySelector<HTMLButtonElement>('#ver-ticket')!.click();
      await esperar(() => document.querySelector('.ticket-preview') !== null);
      expect(document.querySelector('.ticket-preview')?.textContent).toContain('*** 3 PLATOS IGUALES ***');
      document.querySelector<HTMLButtonElement>('.modal-ticket .modal-cancelar')!.click();
      await esperar(() => document.querySelector('.ticket-preview') === null);

      contenedor.querySelector<HTMLButtonElement>('#copiar-pedido')!.click();
      await esperar(() => leerBorrador() !== null);

      expect(document.body.textContent).toContain('Producto B');
      const copia = leerBorrador();
      expect(copia).toMatchObject({
        tipo: 'PARA_LLEVAR',
        nombreCliente: '',
        cantidadPlatos: 3,
      });
      expect(copia?.lineas).toEqual([
        {
          productoId: 10,
          nombre: 'Producto A',
          precioCentavos: 1000,
          cantidad: 2,
          observaciones: 'Revuelto',
        },
      ]);
      expect(copia?.claveIdempotencia).toBeTruthy();
      expect(window.location.hash).toBe('#/nuevo?tipo=PARA_LLEVAR');
    } finally {
      limpiar();
    }
  });

  it('muestra la ronda de adición y oculta agregar productos cuando la comanda está pagada', async () => {
    const detalle: ComandaDetalle = {
      resumen: {
        id: '66666666-6666-4666-8666-666666666666',
        fechaOperativa: '2026-12-08',
        numeroDiario: 7,
        tipoPedido: 'PARA_AQUI',
        nombreCliente: 'Luis',
        totalCentavos: 3500,
        cargoEmpaqueCentavos: 0,
        cantidadPlatos: 1,
        estadoPago: 'PAGADA',
        estadoImpresion: 'VERIFICADO',
        fechaCreacion: '2026-12-08T18:00:00Z',
        fechaPago: '2026-12-08T19:00:00Z',
        reutilizada: false,
      },
      lineas: [
        {
          id: 1,
          productoId: 10,
          nombreProducto: 'Producto A',
          cantidad: 1,
          precioUnitarioCentavos: 1000,
          subtotalCentavos: 1000,
          observaciones: null,
          numeroRonda: 1,
        },
        {
          id: 2,
          productoId: 11,
          nombreProducto: 'Producto B',
          cantidad: 1,
          precioUnitarioCentavos: 2500,
          subtotalCentavos: 2500,
          observaciones: null,
          numeroRonda: 2,
        },
      ],
      trabajos: [
        {
          id: '77777777-7777-4777-8777-777777777777',
          numeroIntento: 2,
          tipoImpresion: 'ADICION',
          estado: 'VERIFICADO',
          fechaCreacion: '2026-12-08T18:30:00Z',
          fechaEnvio: null,
          fechaResultado: '2026-12-08T18:30:01Z',
          idTransporte: null,
          mensajeError: null,
          fechaReporte: null,
          numeroRonda: 2,
        },
      ],
      cantidadPlatos: 1,
    };

    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL) => {
        const url = String(entrada);
        if (url === `/api/comandas/${detalle.resumen.id}`) {
          return respuesta(200, detalle);
        }

        throw new Error(`URL inesperada en la prueba: ${url}`);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderOrdenes(contenedor, {
      nombre: 'ordenes',
      id: detalle.resumen.id,
    });

    try {
      expect(contenedor.querySelector('#agregar-productos')).toBeNull();
      expect(contenedor.querySelector('.etiqueta-ronda')?.textContent).toBe('Adición #2');
      expect(contenedor.querySelector('.trabajo')?.textContent).toContain('Adición #2');
    } finally {
      limpiar();
    }
  });

  it('muestra una comanda a crédito con badge azul, enlace a la cuenta y adiciones disponibles', async () => {
    const detalle: ComandaDetalle = {
      resumen: {
        id: '12121212-1212-4121-8121-121212121212',
        fechaOperativa: '2026-12-08',
        numeroDiario: 9,
        tipoPedido: 'PARA_AQUI',
        nombreCliente: 'Cliente Crédito',
        totalCentavos: 2000,
        cargoEmpaqueCentavos: 0,
        cantidadPlatos: 1,
        estadoPago: 'A_CREDITO',
        estadoImpresion: 'VERIFICADO',
        fechaCreacion: '2026-12-08T18:00:00Z',
        fechaPago: null,
        reutilizada: false,
        clienteCreditoId: 5,
      },
      lineas: [],
      trabajos: [],
      cantidadPlatos: 1,
    };

    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL) => {
        const url = String(entrada);
        if (url === `/api/comandas/${detalle.resumen.id}`) {
          return respuesta(200, detalle);
        }
        throw new Error(`URL inesperada en la prueba: ${url}`);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderOrdenes(contenedor, {
      nombre: 'ordenes',
      id: detalle.resumen.id,
    });

    try {
      expect(contenedor.querySelector('.estado-credito')?.textContent).toBe('CRÉDITO');
      expect(contenedor.querySelector('a[href="#/creditos/5"]')).not.toBeNull();
      expect(contenedor.querySelector('#agregar-productos')).not.toBeNull();
      expect(contenedor.querySelector('#pasar-credito')).toBeNull();
      expect(contenedor.querySelector('#marcar-pagada')).toBeNull();
    } finally {
      limpiar();
    }
  });

  it('permite pasar una comanda SIN_PAGAR a crédito eligiendo un cliente activo', async () => {
    const base: ComandaDetalle = {
      resumen: {
        id: '13131313-1313-4131-8131-131313131313',
        fechaOperativa: '2026-12-08',
        numeroDiario: 10,
        tipoPedido: 'PARA_AQUI',
        nombreCliente: 'Cliente Mostrador',
        totalCentavos: 1500,
        cargoEmpaqueCentavos: 0,
        cantidadPlatos: 1,
        estadoPago: 'SIN_PAGAR',
        estadoImpresion: 'VERIFICADO',
        fechaCreacion: '2026-12-08T18:00:00Z',
        fechaPago: null,
        reutilizada: false,
        clienteCreditoId: null,
      },
      lineas: [],
      trabajos: [],
      cantidadPlatos: 1,
    };
    const actualizada: ComandaDetalle = {
      ...base,
      resumen: {
        ...base.resumen,
        nombreCliente: 'Cliente Crédito',
        estadoPago: 'A_CREDITO',
        clienteCreditoId: 5,
      },
    };
    const cliente = {
      id: 5,
      nombre: 'Cliente Crédito',
      nota: null,
      activo: true,
      fechaCreacion: '2026-12-08T18:00:00Z',
      saldoPendienteCentavos: 0,
      ordenesPendientes: 0,
      ultimaActividad: null,
    };
    let solicitudCredito: RequestInit | undefined;

    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
        const url = String(entrada);
        if (url === `/api/comandas/${base.resumen.id}`) {
          return respuesta(200, base);
        }
        if (url === '/api/creditos/clientes?activos=true') {
          return respuesta(200, [cliente]);
        }
        if (url === `/api/comandas/${base.resumen.id}/credito` && init?.method === 'PUT') {
          solicitudCredito = init;
          return respuesta(200, actualizada);
        }

        throw new Error(`URL inesperada en la prueba: ${url}`);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderOrdenes(contenedor, {
      nombre: 'ordenes',
      id: base.resumen.id,
    });

    try {
      contenedor.querySelector<HTMLButtonElement>('#pasar-credito')!.click();
      await esperar(() => document.querySelector('#modal-cliente-credito') !== null);
      const selector = document.querySelector<HTMLSelectElement>('#modal-cliente-credito')!;
      selector.value = '5';
      selector.dispatchEvent(new Event('change', { bubbles: true }));
      document.querySelector<HTMLButtonElement>('#modal-confirmar-credito')!.click();
      await esperar(() => contenedor.querySelector('.estado-credito')?.textContent === 'CRÉDITO');

      expect(solicitudCredito).toBeDefined();
      expect(JSON.parse(String(solicitudCredito!.body))).toEqual({ clienteCreditoId: 5 });
      expect(contenedor.querySelector('#pasar-credito')).toBeNull();
      expect(contenedor.querySelector('#agregar-productos')).not.toBeNull();
      expect(document.querySelector('.modal-credito')).toBeNull();
    } finally {
      limpiar();
    }
  });
});
