import { describe, expect, it } from 'vitest';
import { suggestIntensity, intensityWarning } from '@/core/training/intensity';
import { recoveryJustified } from '@/core/training/recovery';
import { activeZones, painAdvice, parsePain, runBlockedBy, worstPain, zoneKey, type PainEntry } from './pain';

let n = 0;
const e = (date: string, zone: PainEntry['zone'], level: number, side?: PainEntry['side']): PainEntry => ({ id: `p${n++}`, ts: Date.parse(`${date}T10:00:00`) + n, date, zone, level, ...(side ? { side } : {}) });
const T = '2026-12-17';

describe('molestias y dolores', () => {
  it('zonas activas: últimos 3 días, la peor primero, lado aparte', () => {
    const l = [e('2026-12-16', 'knee', 3, 'l'), e('2026-12-17', 'knee', 5, 'r'), e('2026-12-10', 'back', 6), e('2026-12-15', 'calf', 2)];
    const z = activeZones(l, T);
    expect(z.map((x) => x.key)).toEqual(['knee:r', 'knee:l', 'calf']); // lumbar del 10 ya no está activa
    expect(z[0]!.name).toBe('Rodilla der.');
    expect(worstPain(z)).toBe(5);
    expect(zoneKey({ zone: 'back', side: 'both' })).toBe('back');
  });

  it('cerrar con 0 la saca; tendencia y persistencia', () => {
    expect(activeZones([e('2026-12-16', 'shin', 6), e('2026-12-17', 'shin', 0)], T)).toHaveLength(0);
    const up = activeZones([e('2026-12-13', 'shin', 3), e('2026-12-15', 'shin', 4), e('2026-12-17', 'shin', 6)], T)[0]!;
    expect(up).toMatchObject({ trend: 'up', persistent: true, recentN: 3 });
    expect(painAdvice(up)).toMatch(/en subida/);
    const down = activeZones([e('2026-12-15', 'hip', 6), e('2026-12-17', 'hip', 3)], T)[0]!;
    expect(down.trend).toBe('down');
    // dos registros el mismo día: vale el último
    expect(activeZones([e(T, 'foot', 2), e(T, 'foot', 7)], T)[0]!.series).toEqual([{ date: T, level: 7 }]);
  });

  it('dolor fuerte en piernas frena la carrera; en el hombro no', () => {
    const knee = activeZones([e(T, 'knee', 8, 'l')], T);
    expect(runBlockedBy(knee)?.name).toBe('Rodilla izq.');
    expect(painAdvice(knee[0]!)).toMatch(/no se corre/);
    const sh = activeZones([e(T, 'shoulder', 8)], T);
    expect(runBlockedBy(sh)).toBeNull();
    expect(painAdvice(sh[0]!)).toMatch(/no cargues esa zona/);
  });

  it('el dolor manda en la intensidad y habilita la recuperación', () => {
    const pain = { level: 6, name: 'Rodilla der.' };
    expect(suggestIntensity({ level: 'low', noRest: false, sleepH: 8, pain })).toMatchObject({ i: 'soft' });
    expect(intensityWarning('assault', { level: 'ok', noRest: false, sleepH: 8, pain })).toMatch(/lesión/);
    expect(recoveryJustified({ level: 'ok', noRest: false, sleepDebtH: 0, pain })).toMatchObject({ ok: true, why: 'Dolor en rodilla der. (6/10)' });
    expect(recoveryJustified({ level: 'ok', noRest: false, sleepDebtH: 0, pain: { level: 3, name: 'x' } }).ok).toBe(false);
  });

  it('lo guardado roto no entra; el lado no aplica a zonas centrales', () => {
    expect(parsePain({ id: 'a', ts: 1, date: T, zone: 'knee', level: 4, side: 'l', note: '  bajando  ' })).toMatchObject({ side: 'l', note: 'bajando' });
    expect(parsePain({ id: 'a', ts: 1, date: T, zone: 'back', level: 4, side: 'l' })!.side).toBeUndefined();
    expect(parsePain({ id: 'a', ts: 1, date: T, zone: 'codo', level: 4 })).toBeNull();
    expect(parsePain({ id: 'a', ts: 1, date: T, zone: 'knee', level: 11 })).toBeNull();
    expect(parsePain({ id: 'a', ts: 1, date: T, zone: 'knee', level: 2.5 })).toBeNull();
  });
});
