import { describe, expect, it } from 'vitest';
import { eatenKcal, parseDays } from './days';

describe('parseDays', () => {
  it('normaliza y descarta basura', () => {
    const s = parseDays({
      '2026-12-17': { food: [{ id: 'a', ts: 1, kcal: 300, label: 'x' }, { id: 'b' }], waterMl: 500, checks: { steps: true, bad: 1 } },
      'no-es-fecha': { food: [] },
    })!;
    expect(Object.keys(s)).toEqual(['2026-12-17']);
    expect(s['2026-12-17']!.food).toHaveLength(1);
    expect(s['2026-12-17']!.checks).toEqual({ steps: true });
    expect(s['2026-12-17']!.sleepH).toBeNull();
    expect(eatenKcal(s['2026-12-17']!)).toBe(300);
  });
  it('rechaza no-objetos', () => {
    expect(parseDays([])).toBeNull();
    expect(parseDays('x')).toBeNull();
  });

  it('intensidad: suave y asalto se guardan; estándar y basura no', () => {
    const s = parseDays({ '2026-12-17': { intensity: 'assault' }, '2026-12-16': { intensity: 'standard' }, '2026-12-15': { intensity: 'turbo' } });
    expect(s!['2026-12-17']!.intensity).toBe('assault');
    expect(s!['2026-12-16']!.intensity).toBeUndefined();
    expect(s!['2026-12-15']!.intensity).toBeUndefined();
  });
});
