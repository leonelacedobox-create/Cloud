import { describe, expect, it } from 'vitest';
import { clampDay, parseJump, presetDay, resolveJump, stepDay } from './jump';

// jueves 17 de diciembre de 2026
const T = '2026-12-17';
const day = (raw: string, today = T) => {
  const r = parseJump(raw, today);
  return 'day' in r ? r.day : `ERR ${r.error}`;
};

describe('salto rápido por fecha', () => {
  it('palabras y días hacia atrás', () => {
    expect(day('Hoy')).toBe(T);
    expect(day(' ayer ')).toBe('2026-12-16');
    expect(day('anteayer')).toBe('2026-12-15');
    expect(day('hace 10')).toBe('2026-12-07');
    expect(day('hace 10 días')).toBe('2026-12-07');
    expect(day('-3')).toBe('2026-12-14');
    expect(day('30d')).toBe('2026-11-17');
  });

  it('día de la semana: el último (hoy si coincide)', () => {
    expect(day('jueves')).toBe(T);
    expect(day('el lunes')).toBe('2026-12-14');
    expect(day('MIERCOLES')).toBe('2026-12-16');
    expect(day('viernes')).toBe('2026-12-11');
  });

  it('número suelto: día de este mes o del pasado si no llegó', () => {
    expect(day('3')).toBe('2026-12-03');
    expect(day('17')).toBe(T);
    expect(day('25')).toBe('2026-11-25');
    expect(day('31')).toMatch(/^ERR El día 31 no existe/);
    expect(day('31', '2027-01-05')).toBe('2026-12-31');
  });

  it('dd/mm con y sin año, y AAAA-MM-DD', () => {
    expect(day('3/11')).toBe('2026-11-03');
    expect(day('03.11.25')).toBe('2025-11-03');
    expect(day('3-11-2024')).toBe('2024-11-03');
    expect(day('25/12')).toBe('2025-12-25');
    expect(day('2026-02-09')).toBe('2026-02-09');
    expect(day('29/02/2025')).toBe('ERR Esa fecha no existe.');
    expect(day('29/2')).toBe('ERR Esa fecha no existe.');
    expect(day('29/2', '2028-03-01')).toBe('2028-02-29');
    expect(day('mañana')).toMatch(/^ERR No entendí/);
    expect(day('')).toMatch(/^ERR Escribí una fecha/);
  });

  it('dentro de lo registrado, atajos y pasos', () => {
    expect(resolveJump('2027-01-01', T, '2026-10-01')).toEqual({ error: 'Fecha futura: el calendario no adivina.' });
    expect(resolveJump('1/9', T, '2026-10-01')).toEqual({ error: 'Antes de tus registros: arrancan el 1/10/2026.' });
    expect(resolveJump('ayer', T, '2026-10-01')).toEqual({ day: '2026-12-16' });
    expect(presetDay('week', T, '2026-10-01')).toBe('2026-12-10');
    expect(presetDay('start', T, '2026-10-01')).toBe('2026-10-01');
    expect(clampDay(presetDay('month', T, 'x'), '2026-12-01', T)).toBe('2026-12-01');
    expect(stepDay(T, 1, '2026-12-01', T)).toBeNull();
    expect(stepDay('2026-12-01', -1, '2026-12-01', T)).toBeNull();
    expect(stepDay('2026-12-01', 1, '2026-12-01', T)).toBe('2026-12-02');
  });
});
