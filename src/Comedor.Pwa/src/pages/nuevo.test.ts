import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { AdicionRespuesta, ComandaDetalle, ComandaResumen } from '../models';
import { leerBorrador, leerBorradorAdicion } from '../idempotencia';
import { renderNuevo } from './nuevo';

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

describe('pantalla unificada de nuevo pedido', () => {
  beforeEach(() => {
    localStorage.clear();
    document.body.innerHTML = '';
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    document.body.innerHTML = '';
    document.body.classList.remove('modal-abierto');
    try {
      window.history.replaceState(null, '', '/');
    } catch {
      // El entorno de prueba puede no permitir cambiar la URL.
    }
  });

  it('muestra lista de productos y permite editar y confirmar sin salir de la pantalla', async () => {
    const categoria = { id: 1, nombre: 'Bebidas', orden: 1, activa: true };
    const producto = {
      id: 7,
      categoriaId: 1,
      categoriaNombre: 'Bebidas',
      nombre: 'Café',
      unidad: 'taza',
      precioCentavos: 1500,
      activo: true,
      orden: 1,
      opcionesPreparacion: [],
      imagenUrl: null,
    };
    const resumen: ComandaResumen = {
      id: '11111111-1111-4111-8111-111111111111',
      fechaOperativa: '2026-12-07',
      numeroDiario: 1,
      tipoPedido: 'PARA_AQUI',
      nombreCliente: 'Ana',
      totalCentavos: 1500,
      cargoEmpaqueCentavos: 0,
      cantidadPlatos: 1,
      estadoPago: 'SIN_PAGAR',
      estadoImpresion: 'PENDIENTE',
      fechaCreacion: '2026-12-07T18:00:00Z',
      fechaPago: null,
      reutilizada: false,
    };
    const detalle: ComandaDetalle = {
      resumen: { ...resumen, estadoImpresion: 'VERIFICADO' },
      lineas: [],
      trabajos: [],
      cantidadPlatos: 1,
    };

    let solicitudCreacion: RequestInit | undefined;

    const fetchMock = vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
      const url = String(entrada);

      if (url === '/api/categorias') {
        return respuesta(200, [categoria]);
      }

      if (url === '/api/productos') {
        return respuesta(200, [producto]);
      }

      if (url === '/api/plantillas') {
        return respuesta(200, []);
      }

      if (url === '/api/comandas' && init?.method === 'POST') {
        solicitudCreacion = init;
        return respuesta(201, resumen);
      }

      if (url === `/api/comandas/${resumen.id}`) {
        return respuesta(200, detalle);
      }

      if (url === `/api/impresion/comanda/${resumen.id}/vista-previa`) {
        return respuesta(200, {
          comandaId: resumen.id,
          titulo: 'Comanda 001 · Ana',
          texto: 'COMANDA 001\n1 x Café',
        });
      }

      throw new Error(`URL inesperada en la prueba: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const contenedor = document.createElement('div');
    document.body.append(contenedor);

    const limpiar = await renderNuevo(contenedor, { nombre: 'nuevo', tipo: 'PARA_AQUI' });

    try {
      await esperar(() => contenedor.querySelector('.producto-tarjeta') !== null);
      expect(contenedor.querySelector('#nombre-cliente')).not.toBeNull();
      expect(contenedor.querySelector('.fila-chips')).not.toBeNull();
      expect(contenedor.querySelector('.producto-tarjeta-precio')).toBeNull();
      expect(contenedor.querySelector('.producto-tarjeta-nombre')?.textContent).toBe('Café');
      expect(contenedor.querySelector('#observaciones-generales')).toBeNull();
      expect(contenedor.querySelector('#orden-lineas .orden-vacia')).not.toBeNull();
      expect(contenedor.querySelector<HTMLButtonElement>('#confirmar-pedido')?.disabled).toBe(true);

      const nombre = contenedor.querySelector<HTMLInputElement>('#nombre-cliente')!;
      nombre.value = 'Ana';
      nombre.dispatchEvent(new Event('input', { bubbles: true }));

      contenedor.querySelector<HTMLButtonElement>('.producto-tarjeta')!.click();
      await esperar(() => contenedor.querySelectorAll('.orden-item').length === 1);

      expect(nombre.value).toBe('Ana');
      expect(contenedor.querySelector('#orden-lineas .orden-vacia')).toBeNull();
      expect(contenedor.querySelector<HTMLButtonElement>('#confirmar-pedido')?.disabled).toBe(false);
      const itemOrden = contenedor.querySelector('.orden-item');
      expect(itemOrden?.textContent).toContain('Café');
      expect(itemOrden?.textContent).not.toContain('C$');
      expect(contenedor.textContent).toContain('C$ 15.00');
      expect(contenedor.querySelector<HTMLElement>('#orden-empaque')?.hidden).toBe(true);

      contenedor.querySelector<HTMLButtonElement>('#confirmar-pedido')!.click();
      await esperar(() => contenedor.querySelector('.pagina-resultado') !== null);

      expect(solicitudCreacion).toBeDefined();
      const cabeceras = new Headers(solicitudCreacion!.headers);
      const claveOriginal = cabeceras.get('Idempotency-Key');
      expect(claveOriginal).toBeTruthy();
      const cuerpo = JSON.parse(String(solicitudCreacion!.body));
      expect(cuerpo.nombreCliente).toBe('Ana');
      expect(cuerpo.observacionesGenerales).toBe('');
      expect(cuerpo.lineas).toHaveLength(1);
      expect(cuerpo.lineas[0]).toMatchObject({ productoId: 7, cantidad: 1 });

      expect(contenedor.textContent).toContain('Comanda 001');
      expect(leerBorrador()).toBeNull();

      contenedor.querySelector<HTMLButtonElement>('#ver-ticket')!.click();
      await esperar(() => document.querySelector('.ticket-preview') !== null);
      expect(document.querySelector('.ticket-preview')?.textContent).toContain('COMANDA 001');
      document.querySelector<HTMLButtonElement>('.modal-ticket .modal-cancelar')!.click();
      await esperar(() => document.querySelector('.ticket-preview') === null);

      contenedor.querySelector<HTMLButtonElement>('#repetir-pedido')!.click();
      await esperar(() => contenedor.querySelector('.producto-tarjeta') !== null);
      expect(contenedor.querySelector<HTMLInputElement>('#nombre-cliente')?.value).toBe('');
      expect(contenedor.querySelectorAll('.orden-item')).toHaveLength(1);
      const copia = leerBorrador();
      expect(copia?.nombreCliente).toBe('');
      expect(copia?.lineas).toHaveLength(1);
      expect(copia?.lineas[0]).toMatchObject({
        productoId: 7,
        cantidad: 1,
        observaciones: '',
      });
      expect(copia?.claveIdempotencia).toBeTruthy();
      expect(copia?.claveIdempotencia).not.toBe(claveOriginal);
    } finally {
      limpiar();
    }
  });

  it('exige preparación, cancela el plato rápido completo y conserva la opción elegida', async () => {
    const categoria = { id: 1, nombre: 'Desayunos', orden: 1, activa: true };
    const cafe = {
      id: 7,
      categoriaId: 1,
      categoriaNombre: 'Desayunos',
      nombre: 'Café',
      unidad: 'taza',
      precioCentavos: 1500,
      activo: true,
      orden: 1,
      opcionesPreparacion: [],
      imagenUrl: null,
    };
    const huevos = {
      id: 8,
      categoriaId: 1,
      categoriaNombre: 'Desayunos',
      nombre: 'Huevos fritos',
      unidad: 'orden',
      precioCentavos: 2500,
      activo: true,
      orden: 2,
      opcionesPreparacion: ['Revuelto', 'Entero yema suave'],
      imagenUrl: null,
    };
    const plantilla = {
      id: 1,
      nombre: 'Desayuno rápido',
      activa: true,
      orden: 1,
      precioTotalCentavos: 5500,
      componentes: [
        { productoId: cafe.id, nombreProducto: cafe.nombre, precioCentavos: cafe.precioCentavos, cantidad: 1 },
        { productoId: huevos.id, nombreProducto: huevos.nombre, precioCentavos: huevos.precioCentavos, cantidad: 2 },
      ],
    };

    const fetchMock = vi.fn(async (entrada: RequestInfo | URL) => {
      const url = String(entrada);

      if (url === '/api/categorias') {
        return respuesta(200, [categoria]);
      }

      if (url === '/api/productos') {
        return respuesta(200, [cafe, huevos]);
      }

      if (url === '/api/plantillas') {
        return respuesta(200, [plantilla]);
      }

      throw new Error(`URL inesperada en la prueba: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderNuevo(contenedor, { nombre: 'nuevo', tipo: 'PARA_AQUI' });

    try {
      await esperar(() => contenedor.querySelectorAll('.producto-tarjeta').length === 2);
      expect(
        contenedor.querySelector('[data-producto="8"] .producto-tarjeta-preparacion')?.textContent,
      ).toBe('Elegir preparación');

      contenedor.querySelector<HTMLButtonElement>('[data-producto="8"]')!.click();
      await esperar(() => document.querySelector('.modal-preparacion') !== null);
      expect(document.querySelector('.modal-preparacion input')).toBeNull();
      expect(document.querySelectorAll('.boton-opcion-preparacion')).toHaveLength(2);

      document.querySelector<HTMLButtonElement>('.modal-cancelar')!.click();
      await esperar(() => document.querySelector('.modal-preparacion') === null);
      expect(contenedor.querySelectorAll('.orden-item')).toHaveLength(0);

      contenedor.querySelector<HTMLButtonElement>('[data-producto="8"]')!.click();
      await esperar(() => document.querySelector('.modal-preparacion') !== null);
      document.querySelectorAll<HTMLButtonElement>('.boton-opcion-preparacion')[0]!.click();
      await esperar(() => contenedor.querySelectorAll('.orden-item').length === 1);
      expect(contenedor.querySelector('.orden-item-observacion')?.textContent).toBe('Revuelto');

      contenedor.querySelector<HTMLButtonElement>('[data-filtro="rapidos"]')!.click();
      await esperar(() => contenedor.querySelector('[data-plantilla="1"]') !== null);

      contenedor.querySelector<HTMLButtonElement>('[data-plantilla="1"]')!.click();
      await esperar(() => document.querySelector('.modal-preparacion') !== null);
      document.querySelector<HTMLButtonElement>('.modal-cancelar')!.click();
      await esperar(() => document.querySelector('.modal-preparacion') === null);
      expect(contenedor.querySelectorAll('.orden-item')).toHaveLength(1);

      contenedor.querySelector<HTMLButtonElement>('[data-plantilla="1"]')!.click();
      await esperar(() => document.querySelector('.modal-preparacion') !== null);
      document.querySelectorAll<HTMLButtonElement>('.boton-opcion-preparacion')[1]!.click();
      await esperar(() => contenedor.querySelectorAll('.orden-item').length === 3);

      const nombres = Array.from(contenedor.querySelectorAll('.orden-item-nombre'))
        .map((nodo) => nodo.textContent);
      expect(nombres).toEqual(['Huevos fritos', 'Café', 'Huevos fritos']);
      expect(contenedor.textContent).toContain('Entero yema suave');
    } finally {
      limpiar();
    }
  });

  it('suma C$ 5.00 de empaque solo cuando hay líneas en un pedido para llevar', async () => {
    const categoria = { id: 1, nombre: 'Bebidas', orden: 1, activa: true };
    const producto = {
      id: 7,
      categoriaId: 1,
      categoriaNombre: 'Bebidas',
      nombre: 'Café',
      unidad: 'taza',
      precioCentavos: 1500,
      activo: true,
      orden: 1,
      opcionesPreparacion: [],
      imagenUrl: null,
    };

    const fetchMock = vi.fn(async (entrada: RequestInfo | URL) => {
      const url = String(entrada);

      if (url === '/api/categorias') {
        return respuesta(200, [categoria]);
      }

      if (url === '/api/productos') {
        return respuesta(200, [producto]);
      }

      if (url === '/api/plantillas') {
        return respuesta(200, []);
      }

      throw new Error(`URL inesperada en la prueba: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderNuevo(contenedor, { nombre: 'nuevo', tipo: 'PARA_LLEVAR' });

    try {
      await esperar(() => contenedor.querySelector('.producto-tarjeta') !== null);
      const total = contenedor.querySelector<HTMLElement>('#orden-total')!;
      const empaque = contenedor.querySelector<HTMLElement>('#orden-empaque')!;

      expect(total.textContent).toBe('C$ 0.00');
      expect(empaque.hidden).toBe(true);

      contenedor.querySelector<HTMLButtonElement>('.producto-tarjeta')!.click();
      await esperar(() => contenedor.querySelectorAll('.orden-item').length === 1);

      expect(total.textContent).toBe('C$ 20.00');
      expect(empaque.hidden).toBe(false);
      expect(empaque.textContent).toBe('Empaque +C$ 5.00');

      contenedor.querySelector<HTMLButtonElement>('[data-orden-accion="menos"]')!.click();
      await esperar(() => contenedor.querySelectorAll('.orden-item').length === 0);

      expect(total.textContent).toBe('C$ 0.00');
      expect(empaque.hidden).toBe(true);
    } finally {
      limpiar();
    }
  });

  it('permite cambiar el tipo de pedido desde Nuevo pedido y recalcula el total', async () => {
    const categoria = { id: 1, nombre: 'Bebidas', orden: 1, activa: true };
    const producto = {
      id: 7,
      categoriaId: 1,
      categoriaNombre: 'Bebidas',
      nombre: 'Café',
      unidad: 'taza',
      precioCentavos: 1500,
      activo: true,
      orden: 1,
      opcionesPreparacion: [],
      imagenUrl: null,
    };

    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL) => {
        const url = String(entrada);
        if (url === '/api/categorias') {
          return respuesta(200, [categoria]);
        }
        if (url === '/api/productos') {
          return respuesta(200, [producto]);
        }
        if (url === '/api/plantillas') {
          return respuesta(200, []);
        }
        throw new Error(`URL inesperada en la prueba: ${url}`);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderNuevo(contenedor, { nombre: 'nuevo', tipo: 'PARA_AQUI' });

    try {
      await esperar(() => contenedor.querySelector('.producto-tarjeta') !== null);
      contenedor.querySelector<HTMLButtonElement>('.producto-tarjeta')!.click();
      await esperar(() => contenedor.querySelectorAll('.orden-item').length === 1);

      const total = contenedor.querySelector<HTMLElement>('#orden-total')!;
      const empaque = contenedor.querySelector<HTMLElement>('#orden-empaque')!;
      expect(total.textContent).toBe('C$ 15.00');
      expect(empaque.hidden).toBe(true);

      contenedor.querySelector<HTMLButtonElement>('[data-tipo-pedido="PARA_LLEVAR"]')!.click();
      expect(total.textContent).toBe('C$ 20.00');
      expect(empaque.hidden).toBe(false);
      expect(empaque.textContent).toBe('Empaque +C$ 5.00');
      expect(contenedor.querySelector('#etiqueta-tipo-pedido')?.textContent).toBe('PARA LLEVAR');
      expect(contenedor.querySelector('[data-tipo-pedido="PARA_LLEVAR"]')?.classList.contains('chip-activo')).toBe(true);
      expect(leerBorrador()?.tipo).toBe('PARA_LLEVAR');

      contenedor.querySelector<HTMLButtonElement>('[data-tipo-pedido="PARA_AQUI"]')!.click();
      expect(total.textContent).toBe('C$ 15.00');
      expect(empaque.hidden).toBe(true);
      expect(leerBorrador()?.tipo).toBe('PARA_AQUI');
    } finally {
      limpiar();
    }
  });

  it('controla cantidad de platos, total, empaque, envío y repetición para otro cliente', async () => {
    const categoria = { id: 1, nombre: 'Bebidas', orden: 1, activa: true };
    const producto = {
      id: 7,
      categoriaId: 1,
      categoriaNombre: 'Bebidas',
      nombre: 'Café',
      unidad: 'taza',
      precioCentavos: 1500,
      activo: true,
      orden: 1,
      opcionesPreparacion: [],
      imagenUrl: null,
    };
    const resumen: ComandaResumen = {
      id: '22222222-2222-4222-8222-222222222222',
      fechaOperativa: '2026-12-08',
      numeroDiario: 2,
      tipoPedido: 'PARA_LLEVAR',
      nombreCliente: 'Luis',
      totalCentavos: 6000,
      cargoEmpaqueCentavos: 1500,
      cantidadPlatos: 3,
      estadoPago: 'SIN_PAGAR',
      estadoImpresion: 'VERIFICADO',
      fechaCreacion: '2026-12-08T18:00:00Z',
      fechaPago: null,
      reutilizada: false,
    };
    const detalle: ComandaDetalle = {
      resumen,
      lineas: [],
      trabajos: [],
      cantidadPlatos: 3,
    };

    let solicitudCreacion: RequestInit | undefined;
    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
        const url = String(entrada);
        if (url === '/api/categorias') {
          return respuesta(200, [categoria]);
        }
        if (url === '/api/productos') {
          return respuesta(200, [producto]);
        }
        if (url === '/api/plantillas') {
          return respuesta(200, []);
        }
        if (url === '/api/comandas' && init?.method === 'POST') {
          solicitudCreacion = init;
          return respuesta(201, resumen);
        }
        if (url === `/api/comandas/${resumen.id}`) {
          return respuesta(200, detalle);
        }
        throw new Error(`URL inesperada en la prueba: ${url}`);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderNuevo(contenedor, { nombre: 'nuevo', tipo: 'PARA_LLEVAR' });

    try {
      await esperar(() => contenedor.querySelector('.producto-tarjeta') !== null);
      const total = contenedor.querySelector<HTMLElement>('#orden-total')!;
      const empaque = contenedor.querySelector<HTMLElement>('#orden-empaque')!;
      const platos = contenedor.querySelector<HTMLElement>('#platos-cantidad')!;
      const menos = contenedor.querySelector<HTMLButtonElement>('#platos-menos')!;
      const mas = contenedor.querySelector<HTMLButtonElement>('#platos-mas')!;

      expect(platos.textContent).toBe('1');
      expect(menos.disabled).toBe(true);

      contenedor.querySelector<HTMLButtonElement>('.producto-tarjeta')!.click();
      await esperar(() => contenedor.querySelectorAll('.orden-item').length === 1);
      expect(total.textContent).toBe('C$ 20.00');

      mas.click();
      mas.click();
      expect(platos.textContent).toBe('3');
      expect(total.textContent).toBe('C$ 60.00');
      expect(empaque.hidden).toBe(false);
      expect(empaque.textContent).toBe('Empaque (3 × C$ 5.00)');
      expect(leerBorrador()?.cantidadPlatos).toBe(3);

      const nombre = contenedor.querySelector<HTMLInputElement>('#nombre-cliente')!;
      nombre.value = 'Luis';
      nombre.dispatchEvent(new Event('input', { bubbles: true }));

      contenedor.querySelector<HTMLButtonElement>('#confirmar-pedido')!.click();
      await esperar(() => contenedor.querySelector('.pagina-resultado') !== null);

      expect(solicitudCreacion).toBeDefined();
      const cabeceras = new Headers(solicitudCreacion!.headers);
      const claveOriginal = cabeceras.get('Idempotency-Key');
      const cuerpo = JSON.parse(String(solicitudCreacion!.body));
      expect(cuerpo.cantidadPlatos).toBe(3);
      expect(cuerpo.lineas).toHaveLength(1);
      expect(cuerpo.lineas[0]).toMatchObject({ productoId: 7, cantidad: 1 });

      contenedor.querySelector<HTMLButtonElement>('#repetir-pedido')!.click();
      await esperar(() => contenedor.querySelector('.producto-tarjeta') !== null);
      expect(contenedor.querySelector<HTMLInputElement>('#nombre-cliente')?.value).toBe('');
      expect(contenedor.querySelector<HTMLElement>('#platos-cantidad')?.textContent).toBe('3');
      expect(contenedor.querySelectorAll('.orden-item')).toHaveLength(1);
      expect(contenedor.querySelector<HTMLElement>('#orden-total')?.textContent).toBe('C$ 60.00');
      expect(contenedor.querySelector<HTMLElement>('#orden-empaque')?.textContent).toBe('Empaque (3 × C$ 5.00)');
      const copia = leerBorrador();
      expect(copia?.cantidadPlatos).toBe(3);
      expect(copia?.nombreCliente).toBe('');
      expect(copia?.claveIdempotencia).toBeTruthy();
      expect(copia?.claveIdempotencia).not.toBe(claveOriginal);
    } finally {
      limpiar();
    }
  });

  it('agrega productos a una comanda sin pagar de un plato y muestra el estado de la adición', async () => {
    const categoria = { id: 1, nombre: 'Bebidas', orden: 1, activa: true };
    const producto = {
      id: 7,
      categoriaId: 1,
      categoriaNombre: 'Bebidas',
      nombre: 'Café',
      unidad: 'taza',
      precioCentavos: 1500,
      activo: true,
      orden: 1,
      opcionesPreparacion: [],
      imagenUrl: null,
    };
    const comandaId = '88888888-8888-4888-8888-888888888888';
    const trabajoId = '99999999-9999-4999-8999-999999999999';
    const resumen: ComandaResumen = {
      id: comandaId,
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
    };
    const resumenActualizado: ComandaResumen = {
      ...resumen,
      totalCentavos: 4500,
      estadoImpresion: 'PENDIENTE',
    };
    const detalleInicial: ComandaDetalle = {
      resumen,
      lineas: [],
      trabajos: [],
      cantidadPlatos: 1,
    };
    const detalleActualizado: ComandaDetalle = {
      resumen: resumenActualizado,
      lineas: [
        {
          id: 2,
          productoId: 7,
          nombreProducto: 'Café',
          cantidad: 1,
          precioUnitarioCentavos: 1500,
          subtotalCentavos: 1500,
          observaciones: null,
          numeroRonda: 2,
        },
      ],
      trabajos: [
        {
          id: trabajoId,
          numeroIntento: 2,
          tipoImpresion: 'ADICION',
          estado: 'PENDIENTE',
          fechaCreacion: '2026-12-08T18:30:00Z',
          fechaEnvio: null,
          fechaResultado: null,
          idTransporte: null,
          mensajeError: null,
          fechaReporte: null,
          numeroRonda: 2,
        },
      ],
      cantidadPlatos: 1,
    };
    const respuestaAdicion: AdicionRespuesta = {
      id: 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa',
      comandaId,
      numeroRonda: 2,
      subtotalCentavos: 1500,
      trabajoImpresionId: trabajoId,
      comanda: resumenActualizado,
      reutilizada: false,
    };

    let adicionCreada = false;
    let solicitudAdicion: RequestInit | undefined;
    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
        const url = String(entrada);
        if (url === '/api/categorias') {
          return respuesta(200, [categoria]);
        }
        if (url === '/api/productos') {
          return respuesta(200, [producto]);
        }
        if (url === '/api/plantillas') {
          return respuesta(200, []);
        }
        if (url === `/api/comandas/${comandaId}/adiciones` && init?.method === 'POST') {
          solicitudAdicion = init;
          adicionCreada = true;
          return respuesta(201, respuestaAdicion);
        }
        if (url === `/api/comandas/${comandaId}`) {
          return respuesta(200, adicionCreada ? detalleActualizado : detalleInicial);
        }

        throw new Error(`URL inesperada en la prueba: ${url}`);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderNuevo(contenedor, {
      nombre: 'nuevo',
      tipo: 'PARA_AQUI',
      agregarA: comandaId,
    });

    try {
      await esperar(() => contenedor.querySelector('.producto-tarjeta') !== null);
      expect(contenedor.textContent).toContain('Comanda #004');
      expect(contenedor.textContent).toContain('Ana');
      expect(contenedor.querySelector('#nombre-cliente')).toBeNull();
      expect(contenedor.querySelector('#platos-menos')).toBeNull();
      expect(contenedor.querySelector('#platos-cantidad')).toBeNull();
      expect(contenedor.querySelector<HTMLElement>('#orden-empaque')?.hidden).toBe(false);
      expect(contenedor.querySelector('#orden-empaque')?.textContent).toBe('Empaque ya incluido');

      contenedor.querySelector<HTMLButtonElement>('.producto-tarjeta')!.click();
      await esperar(() => contenedor.querySelectorAll('.orden-item').length === 1);
      expect(contenedor.querySelector('#orden-total')?.textContent).toBe('C$ 15.00');
      expect(contenedor.querySelector('#orden-empaque')?.textContent).toBe('Empaque ya incluido');

      contenedor.querySelector<HTMLButtonElement>('#confirmar-pedido')!.click();
      await esperar(() => contenedor.querySelector('.pagina-resultado') !== null);

      expect(solicitudAdicion).toBeDefined();
      const cabeceras = new Headers(solicitudAdicion!.headers);
      expect(cabeceras.get('Idempotency-Key')).toBeTruthy();
      const cuerpo = JSON.parse(String(solicitudAdicion!.body));
      expect(cuerpo.lineas).toEqual([
        { productoId: 7, cantidad: 1, observaciones: null },
      ]);
      expect(cuerpo.cantidadPlatos).toBeUndefined();
      expect(contenedor.textContent).toContain('Adición #2');
      expect(contenedor.textContent).toContain('Subtotal adición: C$ 15.00');
      expect(contenedor.textContent).toContain('Nuevo total C$ 45.00');
      expect(contenedor.querySelector('#volver-comanda')).not.toBeNull();
      expect(contenedor.querySelector('#ir-inicio')).not.toBeNull();
      expect(leerBorradorAdicion()).toBeNull();

      contenedor.querySelector<HTMLButtonElement>('#volver-comanda')!.click();
      expect(window.location.hash).toBe(`#/ordenes/${comandaId}`);
    } finally {
      limpiar();
    }
  });

  it('permite cargar un pedido a crédito solo con un cliente autorizado activo', async () => {
    const categoria = { id: 1, nombre: 'Bebidas', orden: 1, activa: true };
    const producto = {
      id: 7,
      categoriaId: 1,
      categoriaNombre: 'Bebidas',
      nombre: 'Café',
      unidad: 'taza',
      precioCentavos: 1500,
      activo: true,
      orden: 1,
      opcionesPreparacion: [],
      imagenUrl: null,
    };
    const cliente = {
      id: 5,
      nombre: 'María Crédito',
      nota: null,
      activo: true,
      fechaCreacion: '2026-12-08T18:00:00Z',
      saldoPendienteCentavos: 0,
      ordenesPendientes: 0,
      ultimaActividad: null,
    };
    const resumen: ComandaResumen = {
      id: 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb',
      fechaOperativa: '2026-12-08',
      numeroDiario: 3,
      tipoPedido: 'PARA_AQUI',
      nombreCliente: 'María Crédito',
      totalCentavos: 1500,
      cargoEmpaqueCentavos: 0,
      cantidadPlatos: 1,
      estadoPago: 'A_CREDITO',
      estadoImpresion: 'VERIFICADO',
      fechaCreacion: '2026-12-08T18:00:00Z',
      fechaPago: null,
      reutilizada: false,
      clienteCreditoId: 5,
    };
    const detalle: ComandaDetalle = {
      resumen,
      lineas: [],
      trabajos: [],
      cantidadPlatos: 1,
    };
    let solicitudCreacion: RequestInit | undefined;

    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
        const url = String(entrada);
        if (url === '/api/categorias') {
          return respuesta(200, [categoria]);
        }
        if (url === '/api/productos') {
          return respuesta(200, [producto]);
        }
        if (url === '/api/plantillas') {
          return respuesta(200, []);
        }
        if (url === '/api/creditos/clientes?activos=true') {
          return respuesta(200, [cliente]);
        }
        if (url === '/api/comandas' && init?.method === 'POST') {
          solicitudCreacion = init;
          return respuesta(201, resumen);
        }
        if (url === `/api/comandas/${resumen.id}`) {
          return respuesta(200, detalle);
        }
        throw new Error(`URL inesperada en la prueba: ${url}`);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderNuevo(contenedor, { nombre: 'nuevo', tipo: 'PARA_AQUI' });

    try {
      await esperar(() => contenedor.querySelector('.producto-tarjeta') !== null);
      const checkbox = contenedor.querySelector<HTMLInputElement>('#cargar-credito');
      expect(checkbox).not.toBeNull();
      checkbox!.click();
      await esperar(() => contenedor.querySelector('#cliente-credito') !== null);

      const selector = contenedor.querySelector<HTMLSelectElement>('#cliente-credito')!;
      selector.value = '5';
      selector.dispatchEvent(new Event('change', { bubbles: true }));
      await esperar(() => contenedor.querySelector<HTMLInputElement>('#nombre-cliente')?.value === 'María Crédito');

      const nombre = contenedor.querySelector<HTMLInputElement>('#nombre-cliente')!;
      expect(nombre.value).toBe('María Crédito');
      expect(nombre.readOnly).toBe(true);

      contenedor.querySelector<HTMLButtonElement>('.producto-tarjeta')!.click();
      await esperar(() => contenedor.querySelectorAll('.orden-item').length === 1);
      contenedor.querySelector<HTMLButtonElement>('#confirmar-pedido')!.click();
      await esperar(() => contenedor.querySelector('.pagina-resultado') !== null);

      const cuerpo = JSON.parse(String(solicitudCreacion!.body));
      expect(cuerpo.clienteCreditoId).toBe(5);
      expect(cuerpo.nombreCliente).toBe('María Crédito');
      expect(contenedor.querySelector('.estado-credito')?.textContent).toBe('CRÉDITO');
    } finally {
      limpiar();
    }
  });

  it('muestra tarjetas con imagen o placeholder, nombre y resalta productos en la orden', async () => {
    const categoria = { id: 1, nombre: 'Bebidas', orden: 1, activa: true };
    const conImagen = {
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
    const sinImagen = {
      id: 8,
      categoriaId: 1,
      categoriaNombre: 'Bebidas',
      nombre: 'Agua Pura',
      unidad: 'botella',
      precioCentavos: 800,
      activo: true,
      orden: 20,
      opcionesPreparacion: [],
      imagenUrl: null,
    };

    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL) => {
        const url = String(entrada);
        if (url === '/api/categorias') {
          return respuesta(200, [categoria]);
        }
        if (url === '/api/productos') {
          return respuesta(200, [conImagen, sinImagen]);
        }
        if (url === '/api/plantillas') {
          return respuesta(200, []);
        }
        throw new Error(`URL inesperada en la prueba: ${url}`);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderNuevo(contenedor, { nombre: 'nuevo', tipo: 'PARA_AQUI' });

    try {
      await esperar(() => contenedor.querySelectorAll('.cuadricula-productos .producto-tarjeta').length === 2);
      expect(contenedor.querySelector('#lista-productos-pedido')?.classList.contains('cuadricula-productos')).toBe(true);
      expect(contenedor.querySelector('[data-filtro="todos"]')?.textContent).toBe('Todos');
      expect(contenedor.querySelector('[data-filtro="rapidos"]')?.textContent).toBe('Rápidos');

      const tarjetaConImagen = contenedor.querySelector<HTMLButtonElement>('[data-producto="7"]')!;
      const imagen = tarjetaConImagen.querySelector<HTMLImageElement>('.producto-tarjeta-imagen img')!;
      const placeholderConImagen = tarjetaConImagen.querySelector<HTMLElement>('.producto-tarjeta-placeholder')!;
      expect(imagen.getAttribute('src')).toBe('/media/productos/0123456789abcdef0123456789abcdef.png');
      expect(imagen.hasAttribute('loading')).toBe(false);
      expect(imagen.getAttribute('decoding')).toBe('async');
      expect(placeholderConImagen.hidden).toBe(true);
      expect(tarjetaConImagen.querySelector('.producto-tarjeta-nombre')?.textContent).toBe('Café');
      expect(tarjetaConImagen.querySelector('.producto-tarjeta-precio')).toBeNull();

      const tarjetaSinImagen = contenedor.querySelector<HTMLButtonElement>('[data-producto="8"]')!;
      const placeholderSinImagen = tarjetaSinImagen.querySelector<HTMLElement>('.producto-tarjeta-placeholder')!;
      expect(tarjetaSinImagen.querySelector('.producto-tarjeta-imagen img')).toBeNull();
      expect(placeholderSinImagen.hidden).toBe(false);
      expect(placeholderSinImagen.textContent).toBe('AP');
      expect(tarjetaSinImagen.querySelector('.producto-tarjeta-nombre')?.textContent).toBe('Agua Pura');
      expect(tarjetaSinImagen.querySelector('.producto-tarjeta-precio')).toBeNull();

      tarjetaConImagen.click();
      await esperar(() => contenedor.querySelectorAll('.orden-item').length === 1);
      const insignia = contenedor.querySelector<HTMLElement>('[data-cantidad-producto="7"]')!;
      expect(insignia.textContent).toBe('1');
      expect(insignia.classList.contains('producto-tarjeta-cantidad-visible')).toBe(true);
      expect(tarjetaConImagen.classList.contains('producto-tarjeta-en-orden')).toBe(true);
      expect(tarjetaSinImagen.classList.contains('producto-tarjeta-en-orden')).toBe(false);

      imagen.dispatchEvent(new Event('error'));
      expect(imagen.hidden).toBe(true);
      expect(placeholderConImagen.hidden).toBe(false);
      expect(placeholderConImagen.textContent).toBe('C');
    } finally {
      limpiar();
    }
  });

  it('filtra por categoría y muestra los platos rápidos como tarjetas en la cuadrícula', async () => {
    const bebidas = { id: 1, nombre: 'Bebidas', orden: 1, activa: true };
    const comidas = { id: 2, nombre: 'Comidas', orden: 2, activa: true };
    const cafe = {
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
    const gallopinto = {
      id: 9,
      categoriaId: 2,
      categoriaNombre: 'Comidas',
      nombre: 'Gallopinto',
      unidad: 'porción',
      precioCentavos: 2000,
      activo: true,
      orden: 20,
      opcionesPreparacion: [],
      imagenUrl: null,
    };
    const plantilla = {
      id: 1,
      nombre: 'Café rápido',
      activa: true,
      orden: 1,
      precioTotalCentavos: 1500,
      componentes: [
        { productoId: cafe.id, nombreProducto: cafe.nombre, precioCentavos: cafe.precioCentavos, cantidad: 1 },
      ],
    };

    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL) => {
        const url = String(entrada);
        if (url === '/api/categorias') {
          return respuesta(200, [bebidas, comidas]);
        }
        if (url === '/api/productos') {
          return respuesta(200, [cafe, gallopinto]);
        }
        if (url === '/api/plantillas') {
          return respuesta(200, [plantilla]);
        }
        throw new Error(`URL inesperada en la prueba: ${url}`);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderNuevo(contenedor, { nombre: 'nuevo', tipo: 'PARA_AQUI' });

    try {
      await esperar(() => contenedor.querySelectorAll('.producto-tarjeta').length === 2);

      contenedor.querySelector<HTMLButtonElement>('[data-filtro="1"]')!.click();
      expect(contenedor.querySelectorAll('.producto-tarjeta')).toHaveLength(1);
      expect(contenedor.querySelector('.producto-tarjeta')?.getAttribute('data-producto')).toBe('7');
      expect(contenedor.querySelector('[data-filtro="1"]')?.classList.contains('chip-activo')).toBe(true);

      contenedor.querySelector<HTMLButtonElement>('[data-filtro="rapidos"]')!.click();
      expect(contenedor.querySelectorAll('.producto-tarjeta')).toHaveLength(0);
      const tarjetaRapida = contenedor.querySelector<HTMLButtonElement>('.cuadricula-productos [data-plantilla="1"]');
      expect(tarjetaRapida).not.toBeNull();
      expect(tarjetaRapida?.textContent).toContain('Café rápido');
      expect(tarjetaRapida?.textContent).toContain('C$ 15.00');
      expect(tarjetaRapida?.textContent).toContain('Rápido');

      tarjetaRapida!.click();
      await esperar(() => contenedor.querySelectorAll('.orden-item').length === 1);
      expect(contenedor.querySelector('.orden-item-nombre')?.textContent).toBe('Café');
      expect(contenedor.querySelector<HTMLElement>('#orden-total')?.textContent).toBe('C$ 15.00');

      contenedor.querySelector<HTMLButtonElement>('[data-filtro="todos"]')!.click();
      expect(contenedor.querySelectorAll('.producto-tarjeta')).toHaveLength(2);
    } finally {
      limpiar();
    }
  });
});
