import { beforeEach, describe, expect, it } from 'vitest';
import {
  CLAVE_BORRADOR,
  asegurarClave,
  borrarBorrador,
  crearBorrador,
  generarClave,
  guardarBorrador,
  leerBorrador,
} from './idempotencia';

describe('idempotencia y borrador', () => {
  beforeEach(() => {
    localStorage.clear();
  });

  it('genera claves distintas con formato UUID', () => {
    const primera = generarClave();
    const segunda = generarClave();

    expect(primera).not.toBe(segunda);
    expect(primera).toMatch(
      /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i,
    );
  });

  it('genera la clave una sola vez y la reutiliza', () => {
    const inicial = crearBorrador('PARA_AQUI');
    expect(inicial.claveIdempotencia).toBe('');

    const conClave = asegurarClave(inicial);
    expect(conClave.claveIdempotencia).not.toBe('');

    const otraVez = asegurarClave(conClave);
    expect(otraVez.claveIdempotencia).toBe(conClave.claveIdempotencia);
  });

  it('guarda y recupera el borrador completo', () => {
    const borrador = {
      ...asegurarClave(crearBorrador('PARA_LLEVAR')),
      nombreCliente: 'Peña',
      observacionesGenerales: 'servir rápido',
      lineas: [
        {
          productoId: 1,
          nombre: 'Gallopinto',
          precioCentavos: 3500,
          cantidad: 2,
          observaciones: 'sin sal',
        },
      ],
    };

    guardarBorrador(borrador);
    const recuperado = leerBorrador();

    expect(recuperado).not.toBeNull();
    expect(recuperado?.tipo).toBe('PARA_LLEVAR');
    expect(recuperado?.nombreCliente).toBe('Peña');
    expect(recuperado?.lineas).toHaveLength(1);
    expect(recuperado?.claveIdempotencia).toBe(borrador.claveIdempotencia);
  });

  it('devuelve null ante un borrador corrupto y permite borrarlo', () => {
    localStorage.setItem(CLAVE_BORRADOR, '{no es json');

    expect(leerBorrador()).toBeNull();

    localStorage.setItem(CLAVE_BORRADOR, JSON.stringify({ tipo: 'MESA', lineas: [] }));
    expect(leerBorrador()).toBeNull();

    guardarBorrador(crearBorrador('PARA_AQUI'));
    expect(leerBorrador()).not.toBeNull();
    borrarBorrador();
    expect(leerBorrador()).toBeNull();
  });
});
