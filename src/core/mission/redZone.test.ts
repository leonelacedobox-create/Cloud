import { describe, expect, it } from 'vitest';
import { CRITICAL_KG, redZone, redZoneText } from './redZone';

const base = { currentKg: 90, accomplished: false, expired: false };

describe('redZone', () => {
  it('en la curva o por debajo no hay zona roja', () => {
    expect(redZone({ ...base, deviationKg: 0 }).level).toBe('off');
    expect(redZone({ ...base, deviationKg: 0.1 }).level).toBe('off');
    expect(redZone({ ...base, deviationKg: -3 }).level).toBe('off');
  });
  it('por encima de la curva entra en rojo y en crítica desde 2 kg', () => {
    const z = redZone({ ...base, deviationKg: 0.84 });
    expect(z.level).toBe('red');
    expect(z.kg).toBe(0.84);
    expect(z.km).toBeGreaterThan(0);
    expect(redZone({ ...base, deviationKg: CRITICAL_KG }).level).toBe('critical');
  });
  it('misión cumplida o vencida: apagada', () => {
    expect(redZone({ ...base, deviationKg: 5, accomplished: true }).level).toBe('off');
    expect(redZone({ ...base, deviationKg: 5, expired: true }).level).toBe('off');
  });
  it('NaN no prende la zona', () => {
    expect(redZone({ ...base, deviationKg: NaN }).level).toBe('off');
  });
  it('textos con coma decimal', () => {
    expect(redZoneText(redZone({ ...base, deviationKg: 0.5 })).body).toMatch(/^\+0,50 kg/);
    expect(redZoneText(redZone({ ...base, deviationKg: 3 })).title).toBe('Zona roja crítica');
  });
});
