import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { ClienteCreditoDetalle } from '../models';
import { renderCreditos } from './creditos';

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

function detalleBase(overrides: Partial<ClienteCreditoDetalle> = {}): ClienteCreditoDetalle {
  return {
    cliente: {
      id: 1,
      nombre: 'Cliente Crédito',
      nota: 'Cuenta',
      activo: true,
      fechaCreacion: '2026-12-08T18:00:00Z',
      saldoPendienteCentavos: 3000,
      ordenesPendientes: 1,
      ultimaActividad: '2026-12-08T18:00:00Z',
    },
    totalCargosCentavos: 3000,
    totalAbonosVigentesCentavos: 0,
    comandas: [
      {
        id: '11111111-1111-4111-8111-111111111111',
        fechaOperativa: '2026-12-08',
        numeroDiario: 1,
        tipoPedido: 'PARA_AQUI',
        estadoPago: 'A_CREDITO',
        totalCentavos: 3000,
        fechaCreacion: '2026-12-08T18:00:00Z',
        fechaPago: null,
        cantidadPlatos: 1,
      },
    ],
    abonos: [],
    ...overrides,
  };
}

describe('página de créditos', () => {
  beforeEach(() => {
    localStorage.clear();
    document.body.innerHTML = '';
    vi.spyOn(window, 'confirm').mockReturnValue(true);
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
    document.body.innerHTML = '';
    document.body.classList.remove('modal-abierto');
  });

  it('lista clientes con saldo pendiente y enlace a su cuenta', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => respuesta(200, [
        {
          id: 1,
          nombre: 'Cliente Crédito',
          nota: null,
          activo: true,
          fechaCreacion: '2026-12-08T18:00:00Z',
          saldoPendienteCentavos: 1500,
          ordenesPendientes: 1,
          ultimaActividad: '2026-12-08T18:00:00Z',
        },
      ])),
    );

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderCreditos(contenedor, { nombre: 'creditos' });

    try {
      expect(contenedor.textContent).toContain('Cliente Crédito');
      expect(contenedor.textContent).toContain('C$ 15.00');
      expect(contenedor.querySelector('a[href="#/creditos/1"]')).not.toBeNull();
    } finally {
      limpiar();
    }
  });

  it('registra un abono con confirmación y reutiliza la clave si falla la red', async () => {
    const inicial = detalleBase();
    const actualizado = detalleBase({
      cliente: {
        ...inicial.cliente,
        saldoPendienteCentavos: 2000,
        ordenesPendientes: 1,
      },
      totalAbonosVigentesCentavos: 1000,
      abonos: [
        {
          id: '22222222-2222-4222-8222-222222222222',
          clienteCreditoId: 1,
          montoCentavos: 1000,
          nota: 'Parcial',
          fechaCreacion: '2026-12-08T18:10:00Z',
          fechaOperativa: '2026-12-08',
          anulado: false,
          fechaAnulacion: null,
          motivoAnulacion: null,
        },
      ],
    });
    const respuestaAbono = {
      abono: actualizado.abonos[0],
      cliente: actualizado,
      reutilizada: false,
    };

    let intentosAbono = 0;
    const fetchMock = vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
      const url = String(entrada);
      if (url === '/api/creditos/clientes/1' && (!init?.method || init.method === 'GET')) {
        return respuesta(200, inicial);
      }
      if (url === '/api/creditos/clientes/1/abonos' && init?.method === 'POST') {
        intentosAbono++;
        if (intentosAbono === 1) {
          throw new TypeError('failed to fetch');
        }
        return respuesta(201, respuestaAbono);
      }
      if (url === '/api/creditos/clientes/1/imprimir' && init?.method === 'POST') {
        return respuesta(202, {
          idTrabajo: '33333333-3333-4333-8333-333333333333',
          estado: 'PENDIENTE',
          clienteCreditoId: 1,
        });
      }

      throw new Error(`URL inesperada en la prueba: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const contenedor = document.createElement('div');
    document.body.append(contenedor);
    const limpiar = await renderCreditos(contenedor, { nombre: 'creditos', id: 1 });

    try {
      await esperar(() => contenedor.querySelector('#form-abono') !== null);
      expect(contenedor.textContent).toContain('C$ 30.00');

      const monto = contenedor.querySelector<HTMLInputElement>('#abono-monto')!;
      const nota = contenedor.querySelector<HTMLInputElement>('#abono-nota')!;
      monto.value = '10.00';
      nota.value = 'Parcial';

      const formulario = contenedor.querySelector<HTMLFormElement>('#form-abono')!;
      formulario.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
      await esperar(() => intentosAbono === 1);
      await esperar(() => !contenedor.querySelector<HTMLButtonElement>('#form-abono button')?.disabled);

      monto.value = '10.00';
      nota.value = 'Parcial';
      formulario.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
      await esperar(() => intentosAbono === 2);
      await esperar(() => contenedor.textContent?.includes('C$ 20.00') === true);

      const llamadas = fetchMock.mock.calls
        .filter(([url, init]) => String(url) === '/api/creditos/clientes/1/abonos' && init?.method === 'POST');
      expect(llamadas).toHaveLength(2);
      const clave1 = new Headers(llamadas[0]![1]?.headers).get('Idempotency-Key');
      const clave2 = new Headers(llamadas[1]![1]?.headers).get('Idempotency-Key');
      expect(clave1).toBeTruthy();
      expect(clave2).toBe(clave1);
      expect(JSON.parse(String(llamadas[0]![1]?.body))).toMatchObject({
        montoCentavos: 1000,
        nota: 'Parcial',
        claveIdempotencia: clave1,
      });
      expect(contenedor.textContent).toContain('Parcial');

      contenedor.querySelector<HTMLButtonElement>('#imprimir-comprobante')!.click();
      await esperar(() => fetchMock.mock.calls.some(([url]) => String(url) === '/api/creditos/clientes/1/imprimir'));
    } finally {
      limpiar();
    }
  });

  it('anula un abono pidiendo PIN y actualiza saldo e historial', async () => {
    const inicial = detalleBase({
      cliente: {
        ...detalleBase().cliente,
        saldoPendienteCentavos: 0,
        ordenesPendientes: 0,
      },
      totalAbonosVigentesCentavos: 3000,
      comandas: [
        {
          ...detalleBase().comandas[0]!,
          estadoPago: 'PAGADA',
          fechaPago: '2026-12-08T18:30:00Z',
        },
      ],
      abonos: [
        {
          id: '22222222-2222-4222-8222-222222222222',
          clienteCreditoId: 1,
          montoCentavos: 3000,
          nota: 'Pago total',
          fechaCreacion: '2026-12-08T18:30:00Z',
          fechaOperativa: '2026-12-08',
          anulado: false,
          fechaAnulacion: null,
          motivoAnulacion: null,
        },
      ],
    });
    const anulado = detalleBase({
      cliente: {
        ...inicial.cliente,
        saldoPendienteCentavos: 3000,
        ordenesPendientes: 1,
      },
      abonos: [
        {
          ...inicial.abonos[0]!,
          anulado: true,
          fechaAnulacion: '2026-12-08T19:00:00Z',
          motivoAnulacion: 'Duplicado',
        },
      ],
    });
    let pidioLogin = false;
    let pidioLogout = false;
    let pidioAnular = false;

    vi.stubGlobal(
      'fetch',
      vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
        const url = String(entrada);
        if (url === '/api/creditos/clientes/1') {
          return respuesta(200, inicial);
        }
        if (url === '/api/admin/login' && init?.method === 'POST') {
          pidioLogin = true;
          return respuesta(200, { token: 'token-admin', expiraEn: '2026-12-08T20:00:00Z' });
        }
        if (url === '/api/admin/creditos/abonos/22222222-2222-4222-8222-222222222222/anular' && init?.method === 'POST') {
          pidioAnular = true;
          return respuesta(200, {
            abono: anulado.abonos[0],
            cliente: anulado,
            reutilizada: false,
          });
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
    const limpiar = await renderCreditos(contenedor, { nombre: 'creditos', id: 1 });

    try {
      await esperar(() => contenedor.querySelector('[data-anular-abono]') !== null);
      contenedor.querySelector<HTMLButtonElement>('[data-anular-abono]')!.click();
      await esperar(() => document.querySelector('#modal-pin-anulacion') !== null);
      document.querySelector<HTMLInputElement>('#modal-pin-anulacion')!.value = '2468';
      document.querySelector<HTMLInputElement>('#modal-motivo-anulacion')!.value = 'Duplicado';
      document.querySelector<HTMLButtonElement>('#modal-confirmar-anulacion')!.click();
      await esperar(() => pidioLogin && pidioAnular && pidioLogout);
      await esperar(() => document.querySelector('.modal-pin') === null);
      await esperar(() => contenedor.textContent?.includes('ANULADO') === true || contenedor.textContent?.includes('Anulado') === true);

      expect(contenedor.textContent).toContain('C$ 30.00');
      expect(contenedor.textContent).toContain('Duplicado');
    } finally {
      limpiar();
    }
  });
});
