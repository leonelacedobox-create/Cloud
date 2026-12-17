import { describe, expect, it } from 'vitest';
import { decodeRoute } from '@/core/run/record';
import { generateSim, isSimId, localMs, prng, SIM_DAYS } from './generate';

const TODAY = '2026-12-17';
const NOW = localMs(TODAY, 15);

describe('campaña de prueba (C2 0.0.85)', () => {
  const g = generateSim(TODAY, NOW, 7);
  it('determinista: misma semilla, mismos datos; otra semilla, otros', () => {
    expect(JSON.stringify(generateSim(TODAY, NOW, 7))).toBe(JSON.stringify(g));
    expect(JSON.stringify(generateSim(TODAY, NOW, 8))).not.toBe(JSON.stringify(g));
    const r = prng(1);
    expect([r(), r()].every((x) => x > 0 && x < 1)).toBe(true);
  });
  it(`${SIM_DAYS} días que terminan hoy, sin nada después de ahora`, () => {
    const days = Object.keys(g.days).sort();
    expect(days).toHaveLength(SIM_DAYS + 1);
    expect(days.at(-1)).toBe(TODAY);
    const ts = [
      ...g.weights.map((w) => (w as { ts: number }).ts),
      ...Object.values(g.days).flatMap((d) => (d as { food: { ts: number }[] }).food.map((f) => f.ts)),
      ...g.caffeine.map((c) => (c as { ts: number }).ts),
      ...g.runs.map((r) => r.endedAt),
    ];
    expect(Math.max(...ts)).toBeLessThanOrEqual(NOW + 60_000);
    expect(g.runs.every((r) => r.date < TODAY)).toBe(true);
  });
  it('todo lo generado con id lleva la marca de prueba', () => {
    const ids = [...g.runs, ...g.strength, ...g.workouts, ...g.caffeine, ...g.pains, ...Object.values(g.days).flatMap((d) => (d as { food: unknown[] }).food)].map((x) => (x as { id: string }).id);
    expect(ids.length).toBeGreaterThan(100);
    expect(ids.every(isSimId)).toBe(true);
    expect(isSimId('r12')).toBe(false);
  });
  it('se ve como una campaña: baja de peso, carreras GPS con ruta y splits, alguna manual y con intervalos, días fallados', () => {
    const kg = g.weights.map((w) => (w as { kg: number }).kg);
    expect(kg[0]! - kg.at(-1)!).toBeGreaterThan(3);
    const gps = g.runs.filter((r) => r.source === 'gps');
    expect(gps.length).toBeGreaterThan(12);
    expect(g.runs.some((r) => r.source === 'manual')).toBe(true);
    expect(g.runs.some((r) => r.intervals)).toBe(true);
    const r = gps[0]!;
    expect(decodeRoute(r.route).length).toBeGreaterThan(20);
    expect(r.splitsMs.length).toBe(Math.floor(r.distanceM / 1000));
    expect(Object.values(g.days).some((d) => (d as { food: { junk?: boolean }[] }).food.some((f) => f.junk))).toBe(true);
    expect(g.measures.length).toBeGreaterThanOrEqual(6);
    expect(g.cravings.log.length).toBeGreaterThan(5);
  });
});
