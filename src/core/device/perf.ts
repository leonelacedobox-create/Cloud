import { dec } from '@/core/format/number';
/**
 * Medición liviana en el dispositivo real: cuánto tardó la app en estar en pantalla y cuánto se trabó el hilo
 * principal desde que abrió (tareas de más de 50 ms; Chrome y Android, Safari no las informa).
 */
export interface PerfSnapshot {
  /** ms desde que se pidió la página hasta el primer cuadro con la app dibujada (null: todavía no) */
  readyMs: number | null;
  /** tareas largas desde el arranque (null: el navegador no las informa) */
  longTasks: number | null;
  longMs: number | null;
  /** la peor */
  worstMs: number | null;
}

let readyMs: number | null = null;
let count = 0;
let total = 0;
let worst = 0;
let observing = false;

/** Empezar a contar tareas largas (incluye las anteriores al llamado: `buffered`). */
export function watchLongTasks(): void {
  if (observing || typeof PerformanceObserver === 'undefined') return;
  try {
    if (!PerformanceObserver.supportedEntryTypes?.includes('longtask')) return;
    new PerformanceObserver((l) => {
      for (const e of l.getEntries()) {
        count++;
        total += e.duration;
        worst = Math.max(worst, e.duration);
      }
    }).observe({ type: 'longtask', buffered: true });
    observing = true;
  } catch {
    /* sin soporte */
  }
}

/** Marca «app en pantalla» en el cuadro siguiente al primer render. */
export function markReady(): void {
  if (readyMs !== null || typeof requestAnimationFrame === 'undefined') return;
  requestAnimationFrame(() => {
    readyMs ??= Math.round(performance.now());
  });
}

export const perfSnapshot = (): PerfSnapshot => ({
  readyMs,
  longTasks: observing ? count : null,
  longMs: observing ? Math.round(total) : null,
  worstMs: observing ? Math.round(worst) : null,
});

/** «0,94 s» */
export const fmtSeconds = (ms: number) => `${dec(ms / 1000, 2)} s`;
