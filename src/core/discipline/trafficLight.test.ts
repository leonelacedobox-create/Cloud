import { describe, expect, it } from 'vitest';
import { deficitLight, moveLight, waterLight, worstLight } from './trafficLight';

const at = (h: number) => new Date(2026, 11, 17, h, 0);

describe('semáforo', () => {
  it('déficit', () => {
    expect(deficitLight(0, 0, 1800).light).toBe('amber');
    expect(deficitLight(1000, 3, 1800)).toMatchObject({ light: 'green', value: '800 kcal' });
    expect(deficitLight(1700, 3, 1800).light).toBe('amber');
    expect(deficitLight(1900, 3, 1800)).toMatchObject({ light: 'red', value: '+100 kcal' });
    expect(deficitLight(0, 0, null).light).toBe('amber');
  });
  it('movimiento según la hora', () => {
    expect(moveLight(true, 5, 30, at(9)).light).toBe('green');
    expect(moveLight(false, 0.4, 5, at(20)).light).toBe('amber');
    expect(moveLight(false, 0, 0, at(10)).light).toBe('amber');
    expect(moveLight(false, 0, 0, at(19)).light).toBe('red');
  });
  it('agua', () => {
    expect(waterLight(3000, 3000, at(12)).light).toBe('green');
    expect(waterLight(0, 3000, at(15)).light).toBe('red');
    expect(waterLight(1000, 3000, at(11)).light).toBe('amber');
  });
  it('resumen', () => {
    expect(worstLight(['green', 'amber'])).toBe('amber');
    expect(worstLight(['green', 'red', 'amber'])).toBe('red');
    expect(worstLight(['green'])).toBe('green');
  });
});
