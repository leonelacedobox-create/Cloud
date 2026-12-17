import { describe, expect, it } from 'vitest';
import { paceDiff, pacePresets, paceVerdict } from './paceTarget';

describe('ritmo objetivo', () => {
  it('verde en ritmo o adelante, rojo atrás', () => {
    expect(paceVerdict(330, 330)).toBe('on');
    expect(paceVerdict(335, 330)).toBe('on');
    expect(paceVerdict(336, 330)).toBe('behind');
    expect(paceVerdict(300, 330)).toBe('ahead');
    expect(paceVerdict(null, 330)).toBeNull();
    expect(paceVerdict(330, null)).toBeNull();
  });
  it('diferencia firmada', () => {
    expect(paceDiff(342.4, 330)).toBe(12);
    expect(paceDiff(318, 330)).toBe(-12);
  });
  it('atajos desde el ritmo habitual', () => {
    expect(pacePresets(345).map((p) => p.paceS)).toEqual([345, 335, 325]);
    expect(pacePresets(null).map((p) => p.paceS)).toEqual([360, 330, 300]);
    expect(pacePresets(125)[2]!.paceS).toBe(120);
  });
});
