import { describe, expect, it } from 'vitest';
import { eventDef, HAPTIC_EVENTS, parseHapticMap, PATTERNS, resolvePattern, type HapticEvent } from './haptics';

describe('lenguaje de vibración', () => {
  it('cada evento tiene patrón de fábrica y los de carrera se distinguen entre sí', () => {
    for (const e of HAPTIC_EVENTS) expect(resolvePattern(e.id, {}).length).toBeGreaterThan(0);
    const run: HapticEvent[] = ['km', 'goalDone', 'work', 'rest'];
    const sig = run.map((e) => resolvePattern(e, {}).join(','));
    expect(new Set(sig).size).toBe(run.length);
    // en una evacuación conviven con los de la carrera libre: cada uno con su ritmo
    const evac: HapticEvent[] = ['km', 'lap', 'gpsLost', 'evacGo', 'evacNear', 'evacCritical', 'evacCaught', 'evacExtract', 'evacSurge', 'evacCheckpoint'];
    expect(new Set(evac.map((e) => resolvePattern(e, {}).join(','))).size).toBe(evac.length);
  });
  it('reasignar, apagar e intensidad', () => {
    expect(resolvePattern('km', { km: 'largo' })).toEqual([500]);
    expect(resolvePattern('km', { km: 'off' })).toEqual([]);
    // fuerte: vibraciones ×1,5, pausas iguales
    expect(resolvePattern('km', {}, 'strong')).toEqual([300, 100, 300]);
    expect(resolvePattern('km', {}, 'soft')).toEqual([120, 100, 120]);
    expect(resolvePattern('tap', {}, 'soft')).toEqual([6]);
  });
  it('lee solo reasignaciones válidas', () => {
    expect(parseHapticMap({ km: 'triple', foo: 'doble', lap: 'xx' })).toEqual({ km: 'triple' });
    expect(parseHapticMap(null)).toEqual({});
    expect(eventDef('craving').group).toBe('avisos');
    expect(Object.keys(PATTERNS)).toContain('victoria');
  });
});
