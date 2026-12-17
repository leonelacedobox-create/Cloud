import { describe, expect, it } from 'vitest';
import { mandatoryKm, noMercyOrders, type NoMercyFacts } from './noMercy';

const base: NoMercyFacts = { weighDue: false, weighedToday: true, kcalLeft: 500, foodLogged: true, overKm: 0, trained: true, runKm: 3, waterLeftMl: 0, debtKm: 0, redKg: 0 };

describe('sin piedad', () => {
  it('día cumplido: sin órdenes de castigo, sólo el tope', () => {
    expect(noMercyOrders(base)).toEqual(['Máximo 500 kcal más. Ni una.']);
  });
  it('todo mal, en orden de urgencia', () => {
    expect(noMercyOrders({ ...base, weighDue: true, weighedToday: false, kcalLeft: -300, overKm: 3.3, trained: false, runKm: 7.5, waterLeftMl: 1500, debtKm: 7.5, redKg: 1.2 })).toEqual([
      'Pesate. Ahora.',
      'Pagá 3,3 km. Te pasaste 300 kcal.',
      'Corré 7,5 km.',
      'Tomá 1,5 L.',
      'Deuda: 7,5 km. Pagala.',
      'Zona roja: +1,2 kg. Sin margen.',
    ]);
  });
  it('sin comida registrada', () => {
    expect(noMercyOrders({ ...base, foodLogged: false })[0]).toBe('Registrá cada bocado.');
  });
  it('km obligatorios con piso de 3', () => {
    expect(mandatoryKm(0)).toBe(3);
    expect(mandatoryKm(12.34)).toBe(12.3);
  });
});
