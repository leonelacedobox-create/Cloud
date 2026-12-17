import { describe, expect, it } from 'vitest';
import { classify, computePlan, minRealisticDays } from './deficit';

describe('computePlan', () => {
  it('calcula kg/semana y déficit diario', () => {
    // 12 kg en 84 días (83 entre fechas + día límite)
    const p = computePlan(100, 88, '2027-03-10', '2026-12-17');
    expect(p.daysLeft).toBe(84);
    expect(p.kgPerWeek).toBeCloseTo(1, 5);
    expect(p.dailyDeficitKcal).toBeCloseTo((12 * 7700) / 84, 5);
    expect(p.severity).toBe('agresivo'); // 1%/sem justo
  });

  it('marca irreal cuando el plazo es muy corto', () => {
    const p = computePlan(90, 80, '2026-12-31', '2026-12-17'); // 10 kg en 15 días
    expect(p.severity).toBe('irreal');
  });

  it('sin kilos que bajar: plan neutro', () => {
    const p = computePlan(80, 80, '2027-01-17', '2026-12-17');
    expect(p.kgPerWeek).toBe(0);
    expect(p.severity).toBe('moderado');
  });

  it('fecha vencida: días 0 y déficit infinito', () => {
    const p = computePlan(90, 80, '2026-12-01', '2026-12-17');
    expect(p.daysLeft).toBe(0);
    expect(p.dailyDeficitKcal).toBe(Infinity);
  });
});

describe('classify', () => {
  it('umbrales relativos y techo absoluto', () => {
    expect(classify(0.4, 100)).toBe('moderado');
    expect(classify(0.8, 100)).toBe('agresivo');
    expect(classify(1.2, 100)).toBe('extremo');
    expect(classify(1.6, 100)).toBe('irreal');
    expect(classify(2.1, 160)).toBe('irreal'); // 1.3% pero >2 kg/sem
  });
  it('mínimo de días realistas', () => {
    expect(minRealisticDays(100, 88)).toBe(56); // 1.5 kg/sem → 8 semanas
  });
});
