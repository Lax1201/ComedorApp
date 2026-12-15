import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { ReporteDiario } from '../models';
import { renderVentas } from './ventas';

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

describe('página de ventas del día', () => {
  beforeEach(() => {
    document.body.innerHTML = '';
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
    document.body.innerHTML = '';
  });

  it('muestra gastos, neto y el detalle debajo de los productos vendidos', async () => {
    const reporte: ReporteDiario = {
      fechaOperativa: '2026-12-08',
      cantidadOrdenes: 2,
      totalCentavos: 4500,
      totalCreditoGeneradoCentavos: 1000,
      totalAbonosCreditoCentavos: 500,
      totalGastosCentavos: 1700,
      netoCentavos: 2800,
      productos: [
        {
          productoId: 1,
          nombreProducto: 'Pan',
          precioUnitarioCentavos: 500,
          cantidad: 4,
          subtotalCentavos: 2000,
        },
        {
          productoId: 2,
          nombreProducto: 'Café',
          precioUnitarioCentavos: 2500,
          cantidad: 1,
          subtotalCentavos: 2500,
        },
      ],
      gastos: [
        { concepto: 'Hielo', montoCentavos: 500, fechaCreacion: '2026-12-08T18:00:00Z' },
        { concepto: 'Gas', montoCentavos: 1200, fechaCreacion: '2026-12-08T18:10:00Z' },
      ],
    };

    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL) => {
        const url = String(entrada);
        if (url === '/api/salud') {
          return respuesta(200, {
            estado: 'Ok',
            detalle: 'Lista',
            fechaOperativa: '2026-12-08',
          });
        }
        if (url === '/api/reportes/ventas-diarias?fecha=2026-12-08') {
          return respuesta(200, reporte);
        }

        throw new Error(`URL inesperada en la prueba: ${url}`);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderVentas(contenedor);

    try {
      await esperar(() => contenedor.querySelector('#ver-ticket-reporte') !== null);
      const texto = contenedor.textContent ?? '';
      expect(texto).toContain('Total vendido');
      expect(texto).toContain('C$ 45.00');
      expect(texto).toContain('Vendido a crédito');
      expect(texto).toContain('Abonos cobrados hoy');
      expect(texto).toContain('Gastos del día');
      expect(texto).toContain('C$ 17.00');
      expect(texto).toContain('Neto (Ventas - Gastos)');
      expect(texto).toContain('C$ 28.00');
      expect(texto).toContain('Hielo');
      expect(texto).toContain('C$ 5.00');
      expect(texto).toContain('Gas');
      expect(texto).toContain('C$ 12.00');
      expect(texto).toContain('Total gastos');
      expect(texto.indexOf('Pan')).toBeGreaterThan(-1);
      expect(texto.indexOf('Pan')).toBeLessThan(texto.indexOf('Hielo'));
    } finally {
      limpiar();
    }
  });

  it('sin gastos muestra el mensaje vacío y el neto igual al total vendido', async () => {
    const reporte: ReporteDiario = {
      fechaOperativa: '2026-12-08',
      cantidadOrdenes: 1,
      totalCentavos: 2000,
      productos: [
        {
          productoId: 1,
          nombreProducto: 'Pan',
          precioUnitarioCentavos: 1000,
          cantidad: 2,
          subtotalCentavos: 2000,
        },
      ],
    };

    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL) => {
        const url = String(entrada);
        if (url === '/api/salud') {
          return respuesta(200, {
            estado: 'Ok',
            detalle: 'Lista',
            fechaOperativa: '2026-12-08',
          });
        }
        if (url === '/api/reportes/ventas-diarias?fecha=2026-12-08') {
          return respuesta(200, reporte);
        }

        throw new Error(`URL inesperada en la prueba: ${url}`);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderVentas(contenedor);

    try {
      await esperar(() => contenedor.querySelector('#ver-ticket-reporte') !== null);
      const texto = contenedor.textContent ?? '';
      expect(texto).toContain('Sin gastos registrados para esta fecha.');
      expect(texto).toContain('Gastos del día');
      expect(texto).toContain('Neto (Ventas - Gastos)');
      expect(texto).toContain('C$ 20.00');
    } finally {
      limpiar();
    }
  });
});
