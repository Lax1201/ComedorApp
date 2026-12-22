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

const categoriasMock = [
  { id: 1, nombre: 'Comidas', orden: 1, activa: true },
  { id: 2, nombre: 'Bebidas', orden: 2, activa: true },
];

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
  totalCategorias: 2,
  totalProductos: 1,
  totalPlantillas: 0,
};

function crearMockAdmin(productosIniciales: Producto[]) {
  const estado = {
    productos: productosIniciales.map((producto) => ({ ...producto })),
    llamadas: [] as string[],
    cuerpos: [] as Record<string, unknown>[],
  };

  const fetchMock = vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
    const url = String(entrada);
    const metodo = init?.method ?? 'GET';
    if (url === '/api/admin/categorias' && metodo === 'GET') {
      return respuesta(200, categoriasMock);
    }
    if (url === '/api/admin/productos' && metodo === 'GET') {
      return respuesta(200, estado.productos);
    }
    if (url === '/api/admin/plantillas' && metodo === 'GET') {
      return respuesta(200, []);
    }
    if (url === '/api/admin/creditos/clientes' && metodo === 'GET') {
      return respuesta(200, []);
    }
    if (url === '/api/admin/estado' && metodo === 'GET') {
      return respuesta(200, { ...estadoBase, totalProductos: estado.productos.length });
    }
    if (url === '/api/admin/productos' && metodo === 'POST') {
      const cuerpo = JSON.parse(String(init?.body)) as Record<string, unknown>;
      estado.llamadas.push('POST producto');
      estado.cuerpos.push(cuerpo);
      const id = Math.max(0, ...estado.productos.map((producto) => producto.id)) + 1;
      const creado = productoBase({
        id,
        categoriaId: Number(cuerpo.categoriaId),
        categoriaNombre: categoriasMock.find((categoria) => categoria.id === Number(cuerpo.categoriaId))?.nombre ?? '',
        nombre: String(cuerpo.nombre),
        unidad: String(cuerpo.unidad),
        precioCentavos: Number(cuerpo.precioCentavos),
        activo: Boolean(cuerpo.activo),
        orden: Number(cuerpo.orden),
        opcionesPreparacion: (cuerpo.opcionesPreparacion as string[] | undefined) ?? [],
        imagenUrl: null,
      });
      estado.productos = [...estado.productos, creado];
      return respuesta(201, creado);
    }

    const coincidenciaProducto = url.match(/^\/api\/admin\/productos\/(\d+)$/);
    if (coincidenciaProducto && metodo === 'PUT') {
      const id = Number(coincidenciaProducto[1]);
      const cuerpo = JSON.parse(String(init?.body)) as Record<string, unknown>;
      estado.llamadas.push(`PUT producto ${id}`);
      estado.cuerpos.push(cuerpo);
      const existente = estado.productos.find((producto) => producto.id === id);
      if (!existente) {
        throw new Error(`Producto inexistente en la prueba: ${id}`);
      }

      const actualizado: Producto = {
        ...existente,
        categoriaId: Number(cuerpo.categoriaId),
        categoriaNombre: categoriasMock.find((categoria) => categoria.id === Number(cuerpo.categoriaId))?.nombre ?? '',
        nombre: String(cuerpo.nombre),
        unidad: String(cuerpo.unidad),
        precioCentavos: Number(cuerpo.precioCentavos),
        activo: Boolean(cuerpo.activo),
        orden: Number(cuerpo.orden),
        opcionesPreparacion: (cuerpo.opcionesPreparacion as string[] | undefined) ?? [],
      };
      estado.productos = estado.productos.map((producto) => (producto.id === id ? actualizado : producto));
      return respuesta(200, actualizado);
    }

    const coincidenciaImagen = url.match(/^\/api\/admin\/productos\/(\d+)\/imagen$/);
    if (coincidenciaImagen && metodo === 'POST') {
      const id = Number(coincidenciaImagen[1]);
      estado.llamadas.push(`POST imagen ${id}`);
      const existente = estado.productos.find((producto) => producto.id === id);
      if (!existente) {
        throw new Error(`Producto inexistente para imagen: ${id}`);
      }

      const actualizado: Producto = {
        ...existente,
        imagenUrl: `/media/productos/${String(id).padStart(32, '0')}.png`,
      };
      estado.productos = estado.productos.map((producto) => (producto.id === id ? actualizado : producto));
      return respuesta(200, actualizado);
    }

    if (coincidenciaImagen && metodo === 'DELETE') {
      const id = Number(coincidenciaImagen[1]);
      estado.llamadas.push(`DELETE imagen ${id}`);
      const existente = estado.productos.find((producto) => producto.id === id);
      if (!existente) {
        throw new Error(`Producto inexistente para quitar imagen: ${id}`);
      }

      const actualizado: Producto = { ...existente, imagenUrl: null };
      estado.productos = estado.productos.map((producto) => (producto.id === id ? actualizado : producto));
      return respuesta(200, actualizado);
    }

    throw new Error(`URL inesperada en la prueba: ${metodo} ${url}`);
  });

  return { estado, fetchMock };
}

function archivoPng(): File {
  return new File([new Uint8Array([0x89, 0x50, 0x4e, 0x47])], 'foto.png', { type: 'image/png' });
}

describe('administración: tabla editable de productos', () => {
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

  it('muestra buscador, tabla editable, miniaturas/placeholders y franja compacta de nuevo producto', async () => {
    const productos = [
      productoBase(),
      productoBase({ id: 8, nombre: 'Agua Pura', categoriaId: 2, categoriaNombre: 'Bebidas', imagenUrl: null, orden: 30 }),
      productoBase({
        id: 9,
        nombre: 'Empaque',
        activo: false,
        orden: 999,
        opcionesPreparacion: [],
        imagenUrl: null,
      }),
    ];
    const { fetchMock } = crearMockAdmin(productos);
    vi.stubGlobal('fetch', fetchMock);

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderAdmin(contenedor);

    try {
      await esperar(() => contenedor.querySelector('#tabla-productos tbody tr[data-producto-id]') !== null);
      const buscador = contenedor.querySelector<HTMLInputElement>('#filtro-productos');
      expect(buscador?.type).toBe('search');
      expect(buscador?.placeholder).toBe('Buscar producto por nombre...');
      expect(contenedor.querySelector('#contador-productos')?.textContent).toBe('Mostrando 3 de 3 productos');
      expect(contenedor.querySelectorAll('#tabla-productos thead th')).toHaveLength(9);
      expect(Array.from(contenedor.querySelectorAll('#tabla-productos thead th')).map((th) => th.textContent?.trim())).toEqual([
        'Imagen',
        'Nombre',
        'Categoría',
        'Unidad',
        'Precio (C$)',
        'Opciones de preparación',
        'Orden',
        'Activo',
        'Guardar',
      ]);

      const filas = contenedor.querySelectorAll<HTMLTableRowElement>('#tabla-productos tbody tr[data-producto-id]');
      expect(filas).toHaveLength(3);
      expect(contenedor.querySelector('form.fila-producto')).toBeNull();

      const filaConImagen = contenedor.querySelector<HTMLTableRowElement>('tr[data-producto-id="7"]')!;
      const miniatura = filaConImagen.querySelector<HTMLImageElement>('.miniatura-producto img');
      expect(miniatura?.getAttribute('src')).toBe('/media/productos/0123456789abcdef0123456789abcdef.png');
      expect(filaConImagen.querySelector<HTMLElement>('.miniatura-placeholder')?.hidden).toBe(true);
      const entradaImagen = filaConImagen.querySelector<HTMLInputElement>('input[type="file"][name="imagen"]')!;
      expect(entradaImagen.hidden).toBe(true);
      expect(entradaImagen.getAttribute('accept')).toBe('image/jpeg,image/png,image/webp');
      expect(filaConImagen.querySelector('[data-elegir-imagen-producto="7"]')?.textContent).toBe('Cambiar');
      expect(filaConImagen.querySelector('[data-quitar-imagen-producto="7"]')?.textContent).toBe('Quitar');
      expect(filaConImagen.querySelector<HTMLInputElement>('input[name="nombre"]')?.value).toBe('Gallopinto');

      miniatura!.dispatchEvent(new Event('error'));
      expect(miniatura!.hidden).toBe(true);
      expect(filaConImagen.querySelector<HTMLElement>('.miniatura-placeholder')?.hidden).toBe(false);

      const filaSinImagen = contenedor.querySelector<HTMLTableRowElement>('tr[data-producto-id="8"]')!;
      const placeholderSinImagen = filaSinImagen.querySelector<HTMLElement>('.miniatura-placeholder')!;
      expect(filaSinImagen.querySelector('.miniatura-producto img')).toBeNull();
      expect(placeholderSinImagen.hidden).toBe(false);
      expect(placeholderSinImagen.textContent).toBe('AP');
      expect(filaSinImagen.querySelector('[data-elegir-imagen-producto="8"]')?.textContent).toBe('Subir');
      expect(filaSinImagen.querySelector('[data-quitar-imagen-producto]')).toBeNull();

      const filaInactiva = contenedor.querySelector<HTMLTableRowElement>('tr[data-producto-id="9"]')!;
      expect(filaInactiva.classList.contains('producto-inactivo')).toBe(true);
      const checkbox = filaInactiva.querySelector<HTMLInputElement>('input[name="activo"]')!;
      expect(checkbox.checked).toBe(false);
      expect(checkbox.disabled).toBe(false);

      const nuevo = contenedor.querySelector<HTMLFormElement>('#nuevo-producto')!;
      expect(nuevo.querySelector<HTMLInputElement>('input[name="unidad"]')?.value).toBe('unidad');
      expect(nuevo.querySelector('input[name="orden"]')).toBeNull();
      expect(nuevo.querySelector('input[name="activo"]')).toBeNull();
      expect(nuevo.querySelector('input[name="opcionesPreparacion"]')).toBeNull();
      expect(nuevo.querySelector('input[type="file"][name="imagen"]')?.getAttribute('accept')).toBe(
        'image/jpeg,image/png,image/webp',
      );
    } finally {
      limpiar();
    }
  });

  it('filtra por nombre, guarda fila con imagen conservando el filtro y quita la imagen', async () => {
    const productos = [
      productoBase(),
      productoBase({
        id: 8,
        nombre: 'Café Especial',
        categoriaId: 2,
        categoriaNombre: 'Bebidas',
        precioCentavos: 1800,
        orden: 20,
        imagenUrl: '/media/productos/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.png',
      }),
      productoBase({ id: 9, nombre: 'Pan', categoriaId: 1, categoriaNombre: 'Comidas', orden: 30 }),
    ];
    const { estado, fetchMock } = crearMockAdmin(productos);
    vi.stubGlobal('fetch', fetchMock);

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderAdmin(contenedor);

    try {
      await esperar(() => contenedor.querySelectorAll('#tabla-productos tbody tr[data-producto-id]').length === 3);
      const filtro = contenedor.querySelector<HTMLInputElement>('#filtro-productos')!;
      filtro.value = 'cafe';
      filtro.dispatchEvent(new Event('input', { bubbles: true }));

      const filas = () => Array.from(contenedor.querySelectorAll<HTMLTableRowElement>('#tabla-productos tbody tr[data-producto-id]'));
      expect(filas().find((fila) => fila.dataset.productoId === '8')?.hidden).toBe(false);
      expect(filas().find((fila) => fila.dataset.productoId === '7')?.hidden).toBe(true);
      expect(filas().find((fila) => fila.dataset.productoId === '9')?.hidden).toBe(true);
      expect(contenedor.querySelector('#contador-productos')?.textContent).toBe('Mostrando 1 de 3 productos');

      const fila = contenedor.querySelector<HTMLTableRowElement>('tr[data-producto-id="8"]')!;
      fila.querySelector<HTMLInputElement>('input[name="nombre"]')!.value = 'Café Especial Actualizado';
      fila.querySelector<HTMLInputElement>('input[name="precio"]')!.value = '22.50';
      fila.querySelector<HTMLInputElement>('input[name="opcionesPreparacion"]')!.value = 'Revuelto, Frito';
      const entradaImagen = fila.querySelector<HTMLInputElement>('input[type="file"][name="imagen"]')!;
      Object.defineProperty(entradaImagen, 'files', { value: [archivoPng()], configurable: true });

      contenedor.querySelector<HTMLButtonElement>('[data-guardar-producto="8"]')!.click();
      await esperar(() => estado.llamadas.includes('PUT producto 8') && estado.llamadas.includes('POST imagen 8'));
      expect(estado.llamadas.slice(0, 2)).toEqual(['PUT producto 8', 'POST imagen 8']);
      expect(estado.cuerpos[0]).toMatchObject({
        nombre: 'Café Especial Actualizado',
        categoriaId: 2,
        precioCentavos: 2250,
        activo: true,
        orden: 20,
        opcionesPreparacion: ['Revuelto', 'Frito'],
      });

      await esperar(() => contenedor.querySelector<HTMLInputElement>('#filtro-productos')?.value === 'cafe');
      expect(contenedor.querySelector('#contador-productos')?.textContent).toBe('Mostrando 1 de 3 productos');
      const filaActualizada = contenedor.querySelector<HTMLTableRowElement>('tr[data-producto-id="8"]')!;
      expect(filaActualizada.hidden).toBe(false);
      expect(filaActualizada.querySelector('.miniatura-producto img')?.getAttribute('src')).toBe(
        '/media/productos/00000000000000000000000000000008.png',
      );
      expect(contenedor.querySelector<HTMLTableRowElement>('tr[data-producto-id="7"]')?.hidden).toBe(true);

      contenedor.querySelector<HTMLButtonElement>('[data-quitar-imagen-producto="8"]')!.click();
      await esperar(() => estado.llamadas.includes('DELETE imagen 8'));
      await esperar(() => contenedor.querySelector('[data-quitar-imagen-producto="8"]') === null);
      expect(contenedor.querySelector('tr[data-producto-id="8"] .miniatura-producto img')).toBeNull();
      expect(contenedor.querySelector<HTMLElement>('tr[data-producto-id="8"] .miniatura-placeholder')?.hidden).toBe(false);
      expect(contenedor.querySelector<HTMLInputElement>('#filtro-productos')?.value).toBe('cafe');
    } finally {
      limpiar();
    }
  });

  it('crea un producto con los campos esenciales y sube la imagen después', async () => {
    const { estado, fetchMock } = crearMockAdmin([productoBase()]);
    vi.stubGlobal('fetch', fetchMock);

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderAdmin(contenedor);

    try {
      await esperar(() => contenedor.querySelector('#nuevo-producto') !== null);
      const nuevo = contenedor.querySelector<HTMLFormElement>('#nuevo-producto')!;
      nuevo.querySelector<HTMLInputElement>('input[name="nombre"]')!.value = 'Nuevo con foto';
      nuevo.querySelector<HTMLSelectElement>('select[name="categoriaId"]')!.value = '2';
      nuevo.querySelector<HTMLInputElement>('input[name="precio"]')!.value = '12.50';
      const entradaImagen = nuevo.querySelector<HTMLInputElement>('input[type="file"][name="imagen"]')!;
      Object.defineProperty(entradaImagen, 'files', { value: [archivoPng()], configurable: true });

      nuevo.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
      await esperar(() => estado.llamadas.includes('POST producto') && estado.llamadas.includes('POST imagen 8'));
      expect(estado.llamadas.slice(0, 2)).toEqual(['POST producto', 'POST imagen 8']);
      expect(estado.cuerpos[0]).toEqual({
        categoriaId: 2,
        nombre: 'Nuevo con foto',
        unidad: 'unidad',
        precioCentavos: 1250,
        activo: true,
        orden: 999,
        opcionesPreparacion: [],
      });

      await esperar(() => contenedor.querySelector('tr[data-producto-id="8"] .miniatura-producto img') !== null);
      expect(contenedor.querySelector<HTMLInputElement>('tr[data-producto-id="8"] input[name="nombre"]')?.value).toBe(
        'Nuevo con foto',
      );
    } finally {
      limpiar();
    }
  });

  it('expira la sesión si guardar un producto responde 401', async () => {
    const { fetchMock } = crearMockAdmin([productoBase()]);
    const mockBase = fetchMock.getMockImplementation()!;
    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
        if (String(entrada) === '/api/admin/productos/7' && init?.method === 'PUT') {
          return respuesta(401, {
            title: 'No autorizado',
            detail: 'Sesión vencida.',
          });
        }

        return mockBase(entrada, init);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderAdmin(contenedor);

    try {
      await esperar(() => contenedor.querySelector('[data-guardar-producto="7"]') !== null);
      contenedor.querySelector<HTMLButtonElement>('[data-guardar-producto="7"]')!.click();
      await esperar(() => contenedor.querySelector('#login-admin') !== null);
      expect(sessionStorage.getItem('comedor.admin.token')).toBeNull();
    } finally {
      limpiar();
    }
  });
});
