import { describe, expect, it } from 'vitest';
import { kmToBurn, missionMessage, type MessageInput } from './messages';

const base: MessageInput = {
  accomplished: false,
  expired: false,
  severity: 'agresivo',
  deviationKg: 0,
  remainingKg: 5,
  currentKg: 90,
  weighedToday: true,
  daySeed: 0,
};

describe('missionMessage', () => {
  it('atrasado → rojo con kg exactos', () => {
    const m = missionMessage({ ...base, deviationKg: 0.44 });
    expect(m.tone).toBe('alert');
    expect(m.text).toBe('Vas atrasado 0,4 kg respecto al ritmo ideal. Salí a quemarlo.');
  });
  it('variante con km equivalentes', () => {
    const m = missionMessage({ ...base, deviationKg: 1, daySeed: 1 });
    expect(m.text).toContain(`~${kmToBurn(1, 90).toFixed(0)} km`);
  });
  it('adelantado → verde, en línea → amarillo', () => {
    expect(missionMessage({ ...base, deviationKg: -0.5 }).tone).toBe('ok');
    expect(missionMessage({ ...base, deviationKg: 0.05 }).code).toBe('ON_TRACK');
  });
  it('prioridades: cumplida > vencida > sin pesaje > atrasado', () => {
    expect(missionMessage({ ...base, accomplished: true, expired: true }).code).toBe('DONE');
    expect(missionMessage({ ...base, expired: true, weighedToday: false }).code).toBe('EXPIRED');
    expect(missionMessage({ ...base, weighedToday: false, deviationKg: 2 }).code).toBe('NO_WEIGH');
  });
  it('km para quemar 1 kg a 90 kg ≈ 82.6', () => {
    expect(kmToBurn(1, 90)).toBeCloseTo(82.58, 1);
  });
});

describe('frases propias en el banner', () => {
  it('usa el banco dado y reemplaza todos los marcadores', () => {
    const bank = { behind: ['{kg} kg arriba. {km} km. {kg} kg no se van solos.'], ahead: ['Ventaja {kg}.'], on: ['Exacto.'] };
    const m = missionMessage({ ...base, deviationKg: 1.25, currentKg: 90 }, bank);
    expect(m.code).toBe('BEHIND');
    expect(m.text).toBe(`1,3 kg arriba. ${Math.round((1.25 * 7700) / (90 * 1.036))} km. 1,3 kg no se van solos.`);
    expect(missionMessage({ ...base, deviationKg: -0.5 }, bank).text).toBe('Ventaja 0,5.');
    expect(missionMessage({ ...base, deviationKg: 0 }, bank).text).toBe('Exacto.');
  });
});
