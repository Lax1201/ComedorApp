import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { renderInicio } from './inicio';

function respuesta(estado: number, cuerpo: unknown): Response {
  return {
    ok: estado >= 200 && estado < 300,
    status: estado,
    json: async () => cuerpo,
  } as unknown as Response;
}

describe('pantalla de inicio', () => {
  beforeEach(() => {
    localStorage.clear();
    document.body.innerHTML = '';
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    document.body.innerHTML = '';
  });

  it('muestra Comer aquí en el botón principal sin cambiar el tipo interno', async () => {
    const fetchMock = vi.fn(async (entrada: RequestInfo | URL) => {
      const url = String(entrada);

      if (url === '/api/salud') {
        return respuesta(200, {
          ok: true,
          version: '1.0.0',
          hora: '2026-12-08T18:00:00Z',
          fechaOperativa: '2026-12-08',
          tienda: 'Comedor',
        });
      }

      if (url === '/api/impresion/estado') {
        return respuesta(200, {
          transporte: 'File',
          impresora: 'AON PR-200',
          columnas: 48,
          codePage: { escTId: 19, encodingName: 'ibm858' },
          salud: { estado: 'Ok', detalle: 'Lista', flagsCrudos: '' },
          colaPendiente: 0,
          colaEnProceso: 0,
          colaEnviada: 0,
          pruebasEnCurso: 0,
          pruebasHabilitadas: false,
          ultimoTrabajo: null,
        });
      }

      if (url.startsWith('/api/reportes/ventas-diarias')) {
        return respuesta(200, {
          fechaOperativa: '2026-12-08',
          cantidadOrdenes: 0,
          totalCentavos: 0,
          productos: [],
        });
      }

      throw new Error(`URL inesperada en la prueba: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderInicio(contenedor);

    try {
      const boton = contenedor.querySelector<HTMLAnchorElement>('.boton-aqui');
      expect(boton?.getAttribute('href')).toBe('#/nuevo?tipo=PARA_AQUI');
      expect(boton?.querySelector('strong')?.textContent?.trim()).toBe('Comer aquí');
      expect(contenedor.querySelector('.boton-acceso-secundario[href="#/creditos"]')).not.toBeNull();
      expect(contenedor.querySelector('.boton-acceso-secundario[href="#/gastos"]')).not.toBeNull();
    } finally {
      limpiar();
    }
  });
});
