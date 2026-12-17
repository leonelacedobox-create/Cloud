import { describe, expect, it } from 'vitest';
import { RANKS, rankFor } from './ranks';

describe('ranks', () => {
  it('umbrales crecientes en ambos ejes', () => {
    for (let i = 1; i < RANKS.length; i++) {
      expect(RANKS[i]!.kg).toBeGreaterThan(RANKS[i - 1]!.kg);
      expect(RANKS[i]!.km).toBeGreaterThan(RANKS[i - 1]!.km);
    }
  });
  it('exige ambas condiciones', () => {
    expect(rankFor(0, 0).rank.id).toBe('recluta');
    expect(rankFor(12, 30).rank.id).toBe('soldado'); // muchos kg, pocos km
    expect(rankFor(3, 500).rank.id).toBe('soldado'); // muchos km, pocos kg
    expect(rankFor(10, 175).rank.id).toBe('ejecutor');
    expect(rankFor(-2, 10).rank.id).toBe('recluta'); // subir de peso no da negativo
  });
  it('progreso, faltante y cuello de botella', () => {
    const s = rankFor(5, 90); // cabo → sargento (7 kg, 100 km)
    expect(s.rank.id).toBe('cabo');
    expect(s.next!.id).toBe('sargento');
    expect(s.progress.kg).toBeCloseTo(1 / 3, 6);
    expect(s.progress.km).toBeCloseTo(40 / 50, 6);
    expect(s.need).toEqual({ kg: 2, km: 10 });
    expect(s.bottleneck).toBe('kg');
  });
  it('rango máximo', () => {
    const s = rankFor(40, 900);
    expect(s.rank.id).toBe('leyenda');
    expect(s.next).toBeNull();
    expect(s.bottleneck).toBeNull();
  });
});
