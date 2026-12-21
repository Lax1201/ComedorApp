import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { EstadoAdmin, Producto } from '../models';
import { renderAdmin } from './admin';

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

function productoBase(overrides: Partial<Producto> = {}): Producto {
  return {
    id: 7,
    categoriaId: 1,
    categoriaNombre: 'Comidas',
    nombre: 'Gallopinto',
    unidad: 'unidad',
    precioCentavos: 2000,
    activo: true,
    orden: 10,
    opcionesPreparacion: [],
    imagenUrl: '/media/productos/0123456789abcdef0123456789abcdef.png',
    ...overrides,
  };
}

const estadoBase: EstadoAdmin = {
  version: '1.0.0',
  uptimeSegundos: 60,
  tamanoBaseDatosBytes: 4096,
  ultimoRespaldo: null,
  fechaUltimoRespaldo: null,
  saludImpresora: { estado: 'Ok', detalle: 'Lista', flagsCrudos: '' },
  colaPendiente: 0,
  colaEnProceso: 0,
  colaEnviada: 0,
  ordenesHoy: 0,
  totalHoyCentavos: 0,
  totalCategorias: 1,
  totalProductos: 1,
  totalPlantillas: 0,
};

describe('administración de productos con imágenes', () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    sessionStorage.setItem('comedor.admin.token', 'token-admin');
    sessionStorage.setItem('comedor.admin.expira', new Date(Date.now() + 3600_000).toISOString());
    document.body.innerHTML = '';
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
    document.body.innerHTML = '';
  });

  it('muestra orden 999 por defecto, miniatura, input de imagen y quita imagen', async () => {
    let productos = [productoBase()];
    const llamadas: string[] = [];

    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
        const url = String(entrada);
        const metodo = init?.method ?? 'GET';
        if (url === '/api/admin/categorias' && metodo === 'GET') {
          return respuesta(200, [{ id: 1, nombre: 'Comidas', orden: 1, activa: true }]);
        }
        if (url === '/api/admin/productos' && metodo === 'GET') {
          return respuesta(200, productos);
        }
        if (url === '/api/admin/plantillas' && metodo === 'GET') {
          return respuesta(200, []);
        }
        if (url === '/api/admin/creditos/clientes' && metodo === 'GET') {
          return respuesta(200, []);
        }
        if (url === '/api/admin/estado' && metodo === 'GET') {
          return respuesta(200, estadoBase);
        }
        if (url === '/api/admin/productos/7' && metodo === 'PUT') {
          llamadas.push('PUT producto');
          const cuerpo = JSON.parse(String(init?.body));
          const actualizado = productoBase({ nombre: cuerpo.nombre });
          productos = [actualizado];
          return respuesta(200, actualizado);
        }
        if (url === '/api/admin/productos/7/imagen' && metodo === 'POST') {
          llamadas.push('POST imagen');
          const actualizado = productoBase({
            nombre: productos[0]!.nombre,
            imagenUrl: '/media/productos/abcdef0123456789abcdef0123456789.png',
          });
          productos = [actualizado];
          return respuesta(200, actualizado);
        }
        if (url === '/api/admin/productos/7/imagen' && metodo === 'DELETE') {
          llamadas.push('DELETE imagen');
          const actualizado = productoBase({ nombre: productos[0]!.nombre, imagenUrl: null });
          productos = [actualizado];
          return respuesta(200, actualizado);
        }
        if (url === '/api/admin/productos' && metodo === 'POST') {
          llamadas.push('POST producto');
          const cuerpo = JSON.parse(String(init?.body));
          const creado = productoBase({
            id: 9,
            nombre: cuerpo.nombre,
            unidad: cuerpo.unidad,
            precioCentavos: cuerpo.precioCentavos,
            orden: cuerpo.orden,
            imagenUrl: null,
          });
          productos = [...productos, creado];
          return respuesta(201, creado);
        }
        if (url === '/api/admin/productos/9/imagen' && metodo === 'POST') {
          llamadas.push('POST imagen');
          const creado = { ...productos.find((p) => p.id === 9)!, imagenUrl: '/media/productos/fedcba9876543210fedcba9876543210.png' };
          productos = productos.map((p) => (p.id === 9 ? creado : p));
          return respuesta(200, creado);
        }

        throw new Error(`URL inesperada en la prueba: ${metodo} ${url}`);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderAdmin(contenedor);

    try {
      await esperar(() => contenedor.querySelector('#nuevo-producto') !== null);
      const nuevo = contenedor.querySelector<HTMLFormElement>('#nuevo-producto')!;
      expect(nuevo.querySelector<HTMLInputElement>('input[name="orden"]')?.value).toBe('999');
      const archivoNuevo = nuevo.querySelector<HTMLInputElement>('input[type="file"][name="imagen"]');
      expect(archivoNuevo?.getAttribute('accept')).toBe('image/jpeg,image/png,image/webp');

      const fila = contenedor.querySelector<HTMLFormElement>('[data-producto-id="7"]')!;
      const miniatura = fila.querySelector<HTMLImageElement>('.miniatura-producto img');
      expect(miniatura?.getAttribute('src')).toBe('/media/productos/0123456789abcdef0123456789abcdef.png');
      expect(fila.querySelectorAll('input[type="file"][name="imagen"]')).toHaveLength(1);
      expect(fila.querySelector('[data-quitar-imagen-producto="7"]')?.textContent).toBe('Quitar imagen');
      expect(contenedor.querySelector('[data-miniatura-producto="7"] .miniatura-placeholder')?.hasAttribute('hidden')).toBe(true);

      miniatura!.dispatchEvent(new Event('error'));
      expect(miniatura!.hidden).toBe(true);
      expect(fila.querySelector<HTMLElement>('.miniatura-placeholder')?.hidden).toBe(false);

      const archivo = new File([new Uint8Array([0x89, 0x50, 0x4e, 0x47])], 'foto.png', { type: 'image/png' });
      const entradaImagen = fila.querySelector<HTMLInputElement>('input[type="file"][name="imagen"]')!;
      Object.defineProperty(entradaImagen, 'files', { value: [archivo], configurable: true });
      fila.querySelector<HTMLInputElement>('input[name="nombre"]')!.value = 'Gallopinto especial';
      fila.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));

      await esperar(() => llamadas.includes('POST imagen'));
      await esperar(() => contenedor.querySelector('[data-producto-id="7"] .miniatura-producto img')?.getAttribute('src') === '/media/productos/abcdef0123456789abcdef0123456789.png');
      expect(llamadas.slice(0, 2)).toEqual(['PUT producto', 'POST imagen']);

      contenedor.querySelector<HTMLButtonElement>('[data-quitar-imagen-producto="7"]')!.click();
      await esperar(() => llamadas.includes('DELETE imagen'));
      await esperar(() => contenedor.querySelector('[data-quitar-imagen-producto="7"]') === null);
      expect(contenedor.querySelector('[data-miniatura-producto="7"] .miniatura-producto img')).toBeNull();
      expect(contenedor.querySelector<HTMLElement>('[data-miniatura-producto="7"] .miniatura-placeholder')?.hidden).toBe(false);

      llamadas.length = 0;
      const nuevoActual = contenedor.querySelector<HTMLFormElement>('#nuevo-producto')!;
      nuevoActual.querySelector<HTMLInputElement>('input[name="nombre"]')!.value = 'Nuevo con foto';
      nuevoActual.querySelector<HTMLInputElement>('input[name="precio"]')!.value = '12.50';
      const entradaNueva = nuevoActual.querySelector<HTMLInputElement>('input[type="file"][name="imagen"]')!;
      Object.defineProperty(entradaNueva, 'files', { value: [archivo], configurable: true });
      nuevoActual.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));

      await esperar(() => llamadas.includes('POST producto') && llamadas.includes('POST imagen'));
      expect(llamadas).toEqual(['POST producto', 'POST imagen']);
      await esperar(() => contenedor.querySelector('[data-producto-id="9"] .miniatura-producto img') !== null);
    } finally {
      limpiar();
    }
  });
});
