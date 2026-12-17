import { describe, expect, it } from 'vitest';
import { avgKmh, fmtDuration, fmtKm, fmtKmh, fmtPace, fmtSpeed, paceToKmh, parsePace } from './format';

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

import { parseDuration } from './format';

describe('parseDuration', () => {
  it('formatos aceptados', () => {
    expect(parseDuration('45')).toBe(2_700_000);
    expect(parseDuration('45:30')).toBe(2_730_000);
    expect(parseDuration('1:05:00')).toBe(3_900_000);
  });
  it('rechaza basura', () => {
    expect(parseDuration('')).toBeNull();
    expect(parseDuration('0')).toBeNull();
    expect(parseDuration('5:75')).toBeNull();
    expect(parseDuration('abc')).toBeNull();
  });
  it('velocidad en km/h', () => {
    expect(avgKmh(10_000, 3_600_000)).toBeCloseTo(10, 5);
    expect(avgKmh(40, 60_000)).toBeNull();
    expect(paceToKmh(300)).toBe(12);
    expect(paceToKmh(null)).toBeNull();
    expect(fmtKmh(12.345)).toBe('12.3');
    expect(fmtKmh(null)).toBe('--.-');
    expect(fmtSpeed(300, 'kmh')).toBe('12.0');
    expect(fmtSpeed(300, 'pace')).toBe('5:00');
  });
});
