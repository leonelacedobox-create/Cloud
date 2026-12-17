import { describe, expect, it } from 'vitest';
import { fmtDuration, fmtKm, fmtPace, parsePace } from './format';

describe('formatos de carrera', () => {
  it('duración', () => {
    expect(fmtDuration(0)).toBe('00:00');
    expect(fmtDuration(65_400)).toBe('01:05');
    expect(fmtDuration(3_725_000)).toBe('1:02:05');
  });
  it('ritmo', () => {
    expect(fmtPace(340)).toBe('5:40');
    expect(fmtPace(null)).toBe('--:--');
    expect(fmtPace(5000)).toBe('--:--');
    expect(fmtPace(359.6)).toBe('6:00');
  });
  it('km y parseo de ritmo', () => {
    expect(fmtKm(5432)).toBe('5.43');
    expect(parsePace('5:40')).toBe(340);
    expect(parsePace('5:60')).toBeNull();
    expect(parsePace('abc')).toBeNull();
  });
});
