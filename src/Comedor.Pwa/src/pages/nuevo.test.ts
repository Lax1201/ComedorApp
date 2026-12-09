import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { ComandaDetalle, ComandaResumen } from '../models';
import { leerBorrador } from '../idempotencia';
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
    };
    const resumen: ComandaResumen = {
      id: '11111111-1111-4111-8111-111111111111',
      fechaOperativa: '2026-12-07',
      numeroDiario: 1,
      tipoPedido: 'PARA_AQUI',
      nombreCliente: 'Ana',
      totalCentavos: 1500,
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

      throw new Error(`URL inesperada en la prueba: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const contenedor = document.createElement('div');
    document.body.append(contenedor);

    const limpiar = await renderNuevo(contenedor, { nombre: 'nuevo', tipo: 'PARA_AQUI' });

    try {
      await esperar(() => contenedor.querySelector('.producto-fila') !== null);
      expect(contenedor.querySelector('#nombre-cliente')).not.toBeNull();
      expect(contenedor.querySelector('.fila-chips')).not.toBeNull();
      expect(contenedor.querySelector('.producto-fila-precio')).toBeNull();
      expect(contenedor.querySelector('#observaciones-generales')).toBeNull();
      expect(contenedor.querySelector('#orden-lineas .orden-vacia')).not.toBeNull();
      expect(contenedor.querySelector<HTMLButtonElement>('#confirmar-pedido')?.disabled).toBe(true);

      const nombre = contenedor.querySelector<HTMLInputElement>('#nombre-cliente')!;
      nombre.value = 'Ana';
      nombre.dispatchEvent(new Event('input', { bubbles: true }));

      contenedor.querySelector<HTMLButtonElement>('.producto-fila')!.click();
      await esperar(() => contenedor.querySelectorAll('.orden-item').length === 1);

      expect(nombre.value).toBe('Ana');
      expect(contenedor.querySelector('#orden-lineas .orden-vacia')).toBeNull();
      expect(contenedor.querySelector<HTMLButtonElement>('#confirmar-pedido')?.disabled).toBe(false);
      const itemOrden = contenedor.querySelector('.orden-item');
      expect(itemOrden?.textContent).toContain('Café');
      expect(itemOrden?.textContent).not.toContain('C$');
      expect(contenedor.textContent).toContain('C$ 15.00');

      contenedor.querySelector<HTMLButtonElement>('#confirmar-pedido')!.click();
      await esperar(() => contenedor.querySelector('.pagina-resultado') !== null);

      expect(solicitudCreacion).toBeDefined();
      const cabeceras = new Headers(solicitudCreacion!.headers);
      expect(cabeceras.get('Idempotency-Key')).toBeTruthy();
      const cuerpo = JSON.parse(String(solicitudCreacion!.body));
      expect(cuerpo.nombreCliente).toBe('Ana');
      expect(cuerpo.observacionesGenerales).toBe('');
      expect(cuerpo.lineas).toHaveLength(1);
      expect(cuerpo.lineas[0]).toMatchObject({ productoId: 7, cantidad: 1 });

      expect(contenedor.textContent).toContain('Comanda 001');
      expect(leerBorrador()).toBeNull();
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
      await esperar(() => contenedor.querySelectorAll('.producto-fila').length === 2);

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
});
