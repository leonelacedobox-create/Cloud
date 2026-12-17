import { readBattery, type BatterySample } from '@/core/device/battery';
import { createStore } from '@/core/store/store';
import { onFix } from './gps';
import { runStore } from './run';

/**
 * Rendimiento de la sesión: batería al largar y cada minuto (si el navegador la expone) y cadencia/precisión del
 * GPS. Con eso el informe dice cuánto te costó la carrera en batería y si el GPS dio la talla.
 */
export interface RunPower {
  samples: BatterySample[];
  fixes: number;
  accSum: number;
}

const empty = (): RunPower => ({ samples: [], fixes: 0, accSum: 0 });
export const powerStore = createStore<RunPower>(empty());
export const SAMPLE_EVERY_MS = 60_000;

let timer: ReturnType<typeof setInterval> | null = null;
let unsub: (() => void) | null = null;

async function sample() {
  const b = await readBattery();
  if (b) powerStore.set((p) => ({ ...p, samples: [...p.samples, b].slice(-600) }));
}

function start(reset: boolean) {
  if (reset) powerStore.set(empty());
  void sample();
  timer ??= setInterval(() => void sample(), SAMPLE_EVERY_MS);
  unsub ??= onFix((f) => {
    if (runStore.get().status !== 'running') return;
    powerStore.set((p) => ({ ...p, fixes: p.fixes + 1, accSum: p.accSum + f.acc }));
  });
}

function stop() {
  if (timer !== null) clearInterval(timer);
  timer = null;
  unsub?.();
  unsub = null;
}

let prev = runStore.get().status;
runStore.subscribe(() => {
  const st = runStore.get().status;
  if (st === prev) return;
  // Carrera nueva: se reinicia. Recuperada tras un cierre (pausa → corriendo): se sigue midiendo desde ahí.
  if (st === 'running' && timer === null) start(prev === 'idle' || prev === 'finished');
  else if (st === 'finished') {
    void sample();
    stop();
  } else if (st === 'idle') stop();
  prev = st;
});

/** Lecturas por minuto de tiempo activo y precisión media. */
export function gpsCadence(p: RunPower, activeMs: number): { perMin: number; acc: number } | null {
  if (p.fixes < 2 || activeMs < 60_000) return null;
  return { perMin: p.fixes / (activeMs / 60_000), acc: p.accSum / p.fixes };
}
