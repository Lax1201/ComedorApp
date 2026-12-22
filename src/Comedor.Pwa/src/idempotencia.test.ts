import { beforeEach, describe, expect, it } from 'vitest';
import {
  CLAVE_BORRADOR,
  CLAVE_BORRADOR_ADICION,
  asegurarClave,
  asegurarClaveAdicion,
  borrarBorrador,
  borrarBorradorAdicion,
  crearBorrador,
  crearBorradorAdicion,
  generarClave,
  guardarBorrador,
  guardarBorradorAdicion,
  leerBorrador,
  leerBorradorAdicion,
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
    expect(inicial.cantidadPlatos).toBe(1);
    expect(inicial).not.toHaveProperty('clienteCreditoId');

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
      cantidadPlatos: 3,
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
    expect(recuperado?.cantidadPlatos).toBe(3);
    expect(recuperado?.claveIdempotencia).toBe(borrador.claveIdempotencia);
  });

  it('recupera cantidadPlatos por defecto 1 en borradores anteriores', () => {
    localStorage.setItem(
      CLAVE_BORRADOR,
      JSON.stringify({
        tipo: 'PARA_AQUI',
        nombreCliente: 'Cliente anterior',
        lineas: [],
        observacionesGenerales: '',
        claveIdempotencia: '',
        actualizadoEn: '',
      }),
    );

    expect(leerBorrador()?.cantidadPlatos).toBe(1);
  });

  it('ignora clienteCreditoId de borradores antiguos sin fallar', () => {
    localStorage.setItem(
      CLAVE_BORRADOR,
      JSON.stringify({
        tipo: 'PARA_AQUI',
        nombreCliente: 'Cliente antiguo',
        lineas: [],
        observacionesGenerales: '',
        cantidadPlatos: 1,
        claveIdempotencia: 'clave-vieja',
        actualizadoEn: '',
        clienteCreditoId: 5,
      }),
    );

    const recuperado = leerBorrador();
    expect(recuperado).not.toBeNull();
    expect(recuperado?.nombreCliente).toBe('Cliente antiguo');
    expect(recuperado?.claveIdempotencia).toBe('clave-vieja');
    expect(recuperado).not.toHaveProperty('clienteCreditoId');
  });

  it('guarda y recupera el borrador de adición en su propia clave', () => {
    const borrador = asegurarClaveAdicion({
      ...crearBorradorAdicion('comanda-1'),
      lineas: [
        {
          productoId: 5,
          nombre: 'Pan',
          precioCentavos: 500,
          cantidad: 2,
          observaciones: 'Revuelto',
        },
      ],
    });

    guardarBorradorAdicion(borrador);

    expect(localStorage.getItem(CLAVE_BORRADOR)).toBeNull();
    expect(localStorage.getItem(CLAVE_BORRADOR_ADICION)).not.toBeNull();
    const recuperado = leerBorradorAdicion();
    expect(recuperado?.comandaId).toBe('comanda-1');
    expect(recuperado?.lineas).toHaveLength(1);
    expect(recuperado?.lineas[0]?.observaciones).toBe('Revuelto');
    expect(recuperado?.claveIdempotencia).toBe(borrador.claveIdempotencia);

    borrarBorradorAdicion();
    expect(leerBorradorAdicion()).toBeNull();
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
