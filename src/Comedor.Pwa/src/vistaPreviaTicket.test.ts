import { afterEach, describe, expect, it } from 'vitest';
import { cerrarVistaPreviaTicket, mostrarVistaPreviaTicket } from './vistaPreviaTicket';

describe('vista previa de ticket', () => {
  afterEach(() => {
    cerrarVistaPreviaTicket();
    document.body.innerHTML = '';
    document.body.classList.remove('modal-abierto');
  });

  it('muestra el texto del ticket en un modal y lo cierra correctamente', () => {
    mostrarVistaPreviaTicket('Comanda 001 · Ana', 'COMANDA 001\nTOTAL C$ 10.00');

    const modal = document.querySelector('.modal-ticket');
    expect(modal).not.toBeNull();
    expect(modal?.querySelector('h2')?.textContent).toBe('Comanda 001 · Ana');
    expect(modal?.querySelector('.ticket-preview')?.textContent).toBe('COMANDA 001\nTOTAL C$ 10.00');
    expect(document.body.classList.contains('modal-abierto')).toBe(true);

    modal?.querySelector<HTMLButtonElement>('.modal-cancelar')?.click();

    expect(document.querySelector('.modal-ticket')).toBeNull();
    expect(document.body.classList.contains('modal-abierto')).toBe(false);
  });
});
