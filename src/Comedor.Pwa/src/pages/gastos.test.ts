import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { GastoMiscelaneo, GastosDia } from '../models';
import { renderGastos } from './gastos';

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

function gastoBase(overrides: Partial<GastoMiscelaneo> = {}): GastoMiscelaneo {
  return {
    id: '11111111-1111-4111-8111-111111111111',
    fechaOperativa: '2026-12-08',
    fechaCreacion: '2026-12-08T18:00:00Z',
    concepto: 'Hielo',
    montoCentavos: 1500,
    anulado: false,
    fechaAnulacion: null,
    motivoAnulacion: null,
    ...overrides,
  };
}

function diaBase(overrides: Partial<GastosDia> = {}): GastosDia {
  return {
    fechaOperativa: '2026-12-08',
    totalGastosCentavos: 1500,
    gastos: [gastoBase()],
    conceptosFrecuentes: ['Hielo', 'Gas'],
    ...overrides,
  };
}

describe('página de gastos', () => {
  beforeEach(() => {
    localStorage.clear();
    document.body.innerHTML = '';
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
    document.body.innerHTML = '';
    document.body.classList.remove('modal-abierto');
  });

  it('muestra total, lista y chips, y registra un gasto con idempotencia', async () => {
    const inicial = diaBase();
    const hielo = inicial.gastos[0]!;
    const gas = gastoBase({
      id: '22222222-2222-4222-8222-222222222222',
      concepto: 'Gas',
      montoCentavos: 800,
      fechaCreacion: '2026-12-08T18:10:00Z',
    });
    const actualizado = diaBase({
      totalGastosCentavos: 2300,
      gastos: [gas, hielo],
      conceptosFrecuentes: ['Gas', 'Hielo'],
    });

    let creado = false;
    const fetchMock = vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
      const url = String(entrada);
      if (url === '/api/salud') {
        return respuesta(200, {
          estado: 'Ok',
          detalle: 'Lista',
          fechaOperativa: '2026-12-08',
        });
      }
      if (url === '/api/gastos?fecha=2026-12-08' && (!init?.method || init.method === 'GET')) {
        return respuesta(200, creado ? actualizado : inicial);
      }
      if (url === '/api/gastos' && init?.method === 'POST') {
        creado = true;
        return respuesta(201, gas);
      }

      throw new Error(`URL inesperada en la prueba: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderGastos(contenedor);

    try {
      await esperar(() => contenedor.querySelector('#form-gasto') !== null);
      expect(contenedor.textContent).toContain('C$ 15.00');
      expect(contenedor.textContent).toContain('Hielo');

      const chips = contenedor.querySelectorAll<HTMLButtonElement>('[data-concepto-gasto]');
      expect(chips).toHaveLength(2);
      chips[1]!.click();
      expect(contenedor.querySelector<HTMLInputElement>('#gasto-concepto')!.value).toBe('Gas');

      contenedor.querySelector<HTMLInputElement>('#gasto-monto')!.value = '8.00';
      contenedor
        .querySelector<HTMLFormElement>('#form-gasto')!
        .dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));

      await esperar(() => creado);
      await esperar(() => contenedor.textContent?.includes('C$ 23.00') === true);

      const llamadas = fetchMock.mock.calls.filter(
        ([url, init]) => String(url) === '/api/gastos' && init?.method === 'POST',
      );
      expect(llamadas).toHaveLength(1);
      const cabecera = new Headers(llamadas[0]![1]?.headers).get('Idempotency-Key');
      expect(cabecera).toBeTruthy();
      expect(JSON.parse(String(llamadas[0]![1]?.body))).toMatchObject({
        concepto: 'Gas',
        montoCentavos: 800,
        claveIdempotencia: cabecera,
      });
    } finally {
      limpiar();
    }
  });

  it('reutiliza la clave de idempotencia al reintentar tras un fallo de red', async () => {
    const inicial = diaBase({ totalGastosCentavos: 0, gastos: [], conceptosFrecuentes: [] });
    const creado = gastoBase({ concepto: 'Verduras', montoCentavos: 700 });
    const actualizado = diaBase({
      totalGastosCentavos: 700,
      gastos: [creado],
      conceptosFrecuentes: ['Verduras'],
    });
    let intentos = 0;

    const fetchMock = vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
      const url = String(entrada);
      if (url === '/api/salud') {
        return respuesta(200, {
          estado: 'Ok',
          detalle: 'Lista',
          fechaOperativa: '2026-12-08',
        });
      }
      if (url === '/api/gastos?fecha=2026-12-08' && (!init?.method || init.method === 'GET')) {
        return respuesta(200, intentos > 0 ? actualizado : inicial);
      }
      if (url === '/api/gastos' && init?.method === 'POST') {
        intentos++;
        if (intentos === 1) {
          throw new TypeError('failed to fetch');
        }

        return respuesta(201, creado);
      }

      throw new Error(`URL inesperada en la prueba: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderGastos(contenedor);

    try {
      await esperar(() => contenedor.querySelector('#form-gasto') !== null);
      contenedor.querySelector<HTMLInputElement>('#gasto-concepto')!.value = 'Verduras';
      contenedor.querySelector<HTMLInputElement>('#gasto-monto')!.value = '7.00';
      const formulario = contenedor.querySelector<HTMLFormElement>('#form-gasto')!;

      formulario.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
      await esperar(() => intentos === 1);
      await esperar(() => !formulario.querySelector<HTMLButtonElement>('button[type="submit"]')!.disabled);

      contenedor.querySelector<HTMLInputElement>('#gasto-concepto')!.value = 'Verduras';
      contenedor.querySelector<HTMLInputElement>('#gasto-monto')!.value = '7.00';
      formulario.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
      await esperar(() => intentos === 2);
      await esperar(() => contenedor.textContent?.includes('C$ 7.00') === true);

      const llamadas = fetchMock.mock.calls.filter(
        ([url, init]) => String(url) === '/api/gastos' && init?.method === 'POST',
      );
      expect(llamadas).toHaveLength(2);
      const clave1 = new Headers(llamadas[0]![1]?.headers).get('Idempotency-Key');
      const clave2 = new Headers(llamadas[1]![1]?.headers).get('Idempotency-Key');
      expect(clave1).toBeTruthy();
      expect(clave2).toBe(clave1);
    } finally {
      limpiar();
    }
  });

  it('consulta la fecha seleccionada', async () => {
    const fetchMock = vi.fn(async (entrada: RequestInfo | URL) => {
      const url = String(entrada);
      if (url === '/api/salud') {
        return respuesta(200, {
          estado: 'Ok',
          detalle: 'Lista',
          fechaOperativa: '2026-12-08',
        });
      }
      if (url === '/api/gastos?fecha=2026-12-08') {
        return respuesta(200, diaBase());
      }
      if (url === '/api/gastos?fecha=2026-12-07') {
        return respuesta(200, diaBase({
          fechaOperativa: '2026-12-07',
          totalGastosCentavos: 250,
          gastos: [gastoBase({ fechaOperativa: '2026-12-07', concepto: 'Agua', montoCentavos: 250 })],
          conceptosFrecuentes: ['Agua'],
        }));
      }

      throw new Error(`URL inesperada en la prueba: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderGastos(contenedor);

    try {
      await esperar(() => contenedor.querySelector('#fecha-gastos') !== null);
      const fecha = contenedor.querySelector<HTMLInputElement>('#fecha-gastos')!;
      fecha.value = '2026-12-07';
      fecha.dispatchEvent(new Event('change', { bubbles: true }));
      await esperar(() => contenedor.textContent?.includes('Agua') === true);
      expect(contenedor.textContent).toContain('C$ 2.50');
    } finally {
      limpiar();
    }
  });

  it('anula un gasto pidiendo PIN y actualiza total y estado', async () => {
    const activo = diaBase();
    const anulado = diaBase({
      totalGastosCentavos: 0,
      gastos: [
        gastoBase({
          anulado: true,
          fechaAnulacion: '2026-12-08T19:00:00Z',
          motivoAnulacion: 'Duplicado',
        }),
      ],
      conceptosFrecuentes: [],
    });
    let anuladoEnServidor = false;
    let pidioLogin = false;
    let pidioLogout = false;
    let tokenAnular: string | null = null;

    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
        const url = String(entrada);
        if (url === '/api/salud') {
          return respuesta(200, {
            estado: 'Ok',
            detalle: 'Lista',
            fechaOperativa: '2026-12-08',
          });
        }
        if (url === '/api/gastos?fecha=2026-12-08') {
          return respuesta(200, anuladoEnServidor ? anulado : activo);
        }
        if (url === '/api/admin/login' && init?.method === 'POST') {
          pidioLogin = true;
          return respuesta(200, { token: 'token-admin', expiraEn: '2026-12-08T20:00:00Z' });
        }
        if (
          url === '/api/admin/gastos/11111111-1111-4111-8111-111111111111/anular'
          && init?.method === 'POST'
        ) {
          anuladoEnServidor = true;
          tokenAnular = new Headers(init.headers).get('X-Comedor-Token');
          return respuesta(200, anulado.gastos[0]);
        }
        if (url === '/api/admin/logout' && init?.method === 'POST') {
          pidioLogout = true;
          return respuesta(204, null);
        }

        throw new Error(`URL inesperada en la prueba: ${url}`);
      }),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderGastos(contenedor);

    try {
      await esperar(() => contenedor.querySelector('[data-anular-gasto]') !== null);
      contenedor.querySelector<HTMLButtonElement>('[data-anular-gasto]')!.click();
      await esperar(() => document.querySelector('#modal-pin-gasto') !== null);
      document.querySelector<HTMLInputElement>('#modal-pin-gasto')!.value = '2468';
      document.querySelector<HTMLInputElement>('#modal-motivo-gasto')!.value = 'Duplicado';
      document.querySelector<HTMLButtonElement>('#modal-confirmar-anular-gasto')!.click();

      await esperar(() => contenedor.textContent?.includes('ANULADO') === true);
      await esperar(() => pidioLogout);
      expect(pidioLogin).toBe(true);
      expect(pidioLogout).toBe(true);
      expect(tokenAnular).toBe('token-admin');
      expect(contenedor.textContent).toContain('C$ 0.00');
      expect(contenedor.querySelector('[data-anular-gasto]')).toBeNull();
    } finally {
      limpiar();
    }
  });
});
