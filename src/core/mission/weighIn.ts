import { addDays, dayKey, parseDayKey, type DayKey } from '@/core/time/dates';

export const DEFAULT_WEIGH_AT = '07:30';

/** 'HH:MM' válido → minutos desde medianoche; si no, null. */
export function parseHHMM(s: unknown): number | null {
  if (typeof s !== 'string') return null;
  const m = /^(\d{2}):(\d{2})$/.exec(s);
  if (!m) return null;
  const h = Number(m[1]);
  const min = Number(m[2]);
  return h < 24 && min < 60 ? h * 60 + min : null;
}

export type WeighState = 'done' | 'upcoming' | 'due';

export interface WeighStatus {
  state: WeighState;
  /** día al que corresponde el próximo pesaje (hoy, o mañana si hoy ya está) */
  day: DayKey;
  /** instante del próximo pesaje (o del vencido) */
  at: Date;
  /** ms que faltan (upcoming/done) o que lleva vencido (due) */
  ms: number;
}

const slot = (day: DayKey, minutes: number) => {
  const d = parseDayKey(day);
  d.setHours(Math.floor(minutes / 60), minutes % 60, 0, 0);
  return d;
};

/**
 * Pesaje diario: hoy a la hora fijada. Si ya te pesaste hoy, el próximo es mañana. Pasada la hora sin
 * pesarte queda vencido hasta medianoche (ahí arranca el día siguiente, otra vez pendiente).
 */
export function weighStatus(now: Date, weighAt: string, lastWeighDay: DayKey | null): WeighStatus {
  const min = parseHHMM(weighAt) ?? (parseHHMM(DEFAULT_WEIGH_AT) as number);
  const today = dayKey(now);
  if (lastWeighDay === today) {
    const day = addDays(today, 1);
    const at = slot(day, min);
    return { state: 'done', day, at, ms: at.getTime() - now.getTime() };
  }
  const at = slot(today, min);
  const ms = at.getTime() - now.getTime();
  return ms > 0 ? { state: 'upcoming', day: today, at, ms } : { state: 'due', day: today, at, ms: -ms };
}

/** 3 h 05 min · 12 min · menos de 1 min */
export function fmtSpan(ms: number): string {
  const m = Math.floor(ms / 60_000);
  if (m < 1) return 'menos de 1 min';
  const h = Math.floor(m / 60);
  return h ? `${h} h ${String(m % 60).padStart(2, '0')} min` : `${m} min`;
}
