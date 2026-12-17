import { describe, expect, it } from 'vitest';
import { fmtSpan, parseHHMM, weighStatus } from './weighIn';

const at = (h: number, m = 0) => new Date(2026, 11, 17, h, m);

describe('parseHHMM', () => {
  it('acepta HH:MM válido', () => {
    expect(parseHHMM('07:30')).toBe(450);
    expect(parseHHMM('23:59')).toBe(1439);
  });
  it('rechaza basura', () => {
    for (const s of ['7:30', '24:00', '12:60', '', null, 730]) expect(parseHHMM(s)).toBeNull();
  });
});

describe('weighStatus', () => {
  it('antes de la hora: falta', () => {
    const s = weighStatus(at(6), '07:30', '2026-12-16');
    expect(s.state).toBe('upcoming');
    expect(s.ms).toBe(90 * 60_000);
  });
  it('pasada la hora sin pesarse: vencido', () => {
    const s = weighStatus(at(9, 15), '07:30', null);
    expect(s.state).toBe('due');
    expect(fmtSpan(s.ms)).toBe('1 h 45 min');
  });
  it('ya pesado hoy: el próximo es mañana', () => {
    const s = weighStatus(at(9), '07:30', '2026-12-17');
    expect(s.state).toBe('done');
    expect(s.day).toBe('2026-12-18');
    expect(s.ms).toBe((22 * 60 + 30) * 60_000);
  });
  it('hora inválida usa la de por defecto', () => {
    expect(weighStatus(at(7), 'xx', null).state).toBe('upcoming');
  });
  it('fmtSpan', () => {
    expect(fmtSpan(30_000)).toBe('menos de 1 min');
    expect(fmtSpan(12 * 60_000)).toBe('12 min');
  });
});
