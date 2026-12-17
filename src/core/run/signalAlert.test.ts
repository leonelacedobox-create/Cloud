import { describe, expect, it } from 'vitest';
import { NO_LOSS, SIGNAL_ALERT_S, watchSignal, type SignalWatch } from './signalAlert';

const run = (w: SignalWatch, now: number, lastFixT: number | null, o: { blocked?: boolean; running?: boolean } = {}) =>
  watchSignal(w, { now, lastFixT, blocked: o.blocked ?? false, running: o.running ?? true });

describe('aviso de señal perdida en carrera', () => {
  it('avisa una vez tras 15 s sin lecturas + 20 s de corte, y al volver', () => {
    let w = NO_LOSS;
    const ev: (string | null)[] = [];
    for (let t = 0; t <= 60_000; t += 2000) {
      const r = run(w, t, t <= 10_000 ? t : 10_000);
      w = r.w;
      ev.push(r.event);
    }
    expect(ev.filter((e) => e === 'lost')).toHaveLength(1);
    // corte desde t=26 s (16 s sin lectura): aviso a los 46 s
    expect(ev.indexOf('lost') * 2000).toBe(26_000 + SIGNAL_ALERT_S * 1000);
    const back = run(w, 62_000, 61_000);
    expect(back.event).toBe('back');
    expect(back.w).toEqual(NO_LOSS);
  });

  it('un corte corto no avisa ni dice «volvió»', () => {
    let w = run(NO_LOSS, 30_000, 10_000).w;
    w = run(w, 40_000, 10_000).w;
    const r = run(w, 42_000, 41_500);
    expect(r.event).toBeNull();
  });

  it('permiso quitado: cuenta como corte aunque la última lectura sea reciente', () => {
    let w = run(NO_LOSS, 0, 0, { blocked: true }).w;
    expect(run(w, 20_000, 19_000, { blocked: true }).event).toBe('lost');
    w = run(w, 20_000, 19_000, { blocked: true }).w;
    expect(run(w, 22_000, 21_000, { blocked: true }).event).toBeNull();
  });

  it('en pausa no avisa y el reloj del corte vuelve a cero', () => {
    let w = run(NO_LOSS, 30_000, null).w;
    w = run(w, 45_000, null, { running: false }).w;
    expect(w.lostSince).toBeNull();
    expect(run(w, 46_000, null).event).toBeNull();
  });
});
