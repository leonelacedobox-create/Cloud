import { describe, expect, it } from 'vitest';
import { milestones, newlyReached, nextMilestone } from './milestones';

const pts = [
  { date: '2026-10-01', kg: 100 },
  { date: '2026-10-10', kg: 98.4 },
  { date: '2026-10-20', kg: 97.9 },
  { date: '2026-11-01', kg: 96.5 },
  { date: '2026-11-05', kg: 98.2 },
];

describe('metas intermedias', () => {
  it('cada 2 kg hasta la meta, con fecha y días', () => {
    const ms = milestones(pts, 100, 93, '2026-10-01', 2);
    expect(ms.map((m) => [m.kg, m.day, m.tookDays, m.final])).toEqual([
      [98, '2026-10-20', 19, false],
      [96, null, null, false],
      [94, null, null, false],
      [93, null, null, true],
    ]);
  });
  it('cada 3 kg; volver a subir no borra el hito', () => {
    const ms = milestones(pts, 100, 93, '2026-10-01', 3);
    expect(ms.map((m) => m.kg)).toEqual([97, 94, 93]);
    expect(ms[0]!.day).toBe('2026-11-01');
  });
  it('próximo hito y nuevos', () => {
    const ms = milestones(pts, 100, 93, '2026-10-01', 2);
    expect(nextMilestone(ms, 98.2)).toMatchObject({ leftKg: 2.2 });
    const before = milestones(pts.slice(0, 2), 100, 93, '2026-10-01', 2);
    expect(newlyReached(before, ms).map((m) => m.kg)).toEqual([98]);
  });
  it('sin nada que bajar', () => {
    expect(milestones(pts, 90, 93, '2026-10-01', 2)).toEqual([]);
  });
});
