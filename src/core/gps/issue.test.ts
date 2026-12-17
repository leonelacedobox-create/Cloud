import { describe, expect, it } from 'vitest';
import { detectPlatform, gpsIssue, NO_FIX_S, type IssueInput } from './issue';

const base: IssueInput = { status: 'acquiring', perm: 'prompt', ageS: null, searchingS: 5, acc: null, running: false, platform: 'android' };
const at = (o: Partial<IssueInput>) => gpsIssue({ ...base, ...o });

describe('diagnóstico del GPS', () => {
  it('sin HTTPS o sin GPS: sin reintento', () => {
    expect(at({ status: 'insecure' })).toMatchObject({ code: 'insecure', retry: false });
    expect(at({ status: 'unsupported' })).toMatchObject({ code: 'unsupported', retry: false });
  });

  it('bloqueado (el navegador ya no pregunta) vs rechazado (se puede volver a pedir)', () => {
    const b = at({ status: 'denied', perm: 'denied' })!;
    expect(b.code).toBe('blocked');
    expect(b.steps[0]).toMatch(/candado/);
    expect(at({ status: 'denied', perm: 'denied', platform: 'ios' })!.steps[0]).toMatch(/Localización/);
    expect(at({ status: 'denied', perm: 'denied', platform: 'native' })!.steps[0]).toMatch(/Información de la app/);
    expect(at({ status: 'denied', perm: 'prompt' })!.code).toBe('denied');
    expect(at({ status: 'denied', perm: 'unknown' })!.code).toBe('denied');
  });

  it('ubicación del teléfono apagada: encenderla, y en Android la precisión de Google', () => {
    const a = at({ status: 'unavailable' })!;
    expect(a.code).toBe('off');
    expect(a.steps.join(' ')).toMatch(/panel rápido.*Precisión de la ubicación de Google/);
    expect(at({ status: 'unavailable', platform: 'ios' })!.steps.join(' ')).not.toMatch(/Google/);
  });

  it('ubicación aproximada: precisión de kilómetros', () => {
    const a = at({ status: 'weak', acc: 1800, ageS: 2 })!;
    expect(a.code).toBe('approx');
    expect(a.title).toMatch(/±1\.8 km/);
    expect(at({ status: 'weak', acc: 60, ageS: 2 })).toBeNull();
  });

  it('sin satélites tras 45 s buscando', () => {
    expect(at({ searchingS: NO_FIX_S - 1 })).toBeNull();
    const n = at({ searchingS: NO_FIX_S })!;
    expect(n.code).toBe('no-fix');
    expect(n.title).toMatch(/45 s/);
  });

  it('en carrera: señal perdida tras 15 s sin lecturas; aproximada y sin satélites no aplican', () => {
    expect(at({ running: true, status: 'locked', ageS: 3, acc: 5 })).toBeNull();
    expect(at({ running: true, status: 'weak', ageS: 16, acc: 5 })!.code).toBe('lost');
    expect(at({ running: true, status: 'denied', perm: 'denied' })!.code).toBe('blocked');
  });

  it('todo bien o apagado: nada', () => {
    expect(at({ status: 'locked', ageS: 1, acc: 6 })).toBeNull();
    expect(at({ status: 'off' })).toBeNull();
  });

  it('plataforma', () => {
    expect(detectPlatform({ userAgent: 'Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X)' }, false)).toBe('ios');
    expect(detectPlatform({ userAgent: 'x', platform: 'MacIntel', maxTouchPoints: 5 }, false)).toBe('ios');
    expect(detectPlatform({ userAgent: 'Mozilla/5.0 (Linux; Android 14)' }, false)).toBe('android');
    expect(detectPlatform({ userAgent: 'Mozilla/5.0 (Linux; Android 14)' }, true)).toBe('native');
    expect(detectPlatform({ userAgent: 'Mozilla/5.0 (X11; Linux x86_64)' }, false)).toBe('other');
  });
});
