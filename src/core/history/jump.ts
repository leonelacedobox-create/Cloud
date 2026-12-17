/** Salto rápido por fecha: atajos y lectura de lo que se escribe («ayer», «3/11», «hace 10», «lunes»). Lógica pura. */
import { addDays, parseDayKey, type DayKey } from '@/core/time/dates';
import { WEEKDAY_NAMES } from './month';

export type JumpPreset = 'today' | 'yesterday' | 'week' | 'month' | 'start';

export const JUMP_PRESETS: readonly { id: JumpPreset; label: string; aria: string }[] = [
  { id: 'today', label: 'Hoy', aria: 'Ir a hoy' },
  { id: 'yesterday', label: 'Ayer', aria: 'Ir a ayer' },
  { id: 'week', label: '−7 d', aria: 'Ir a hace 7 días' },
  { id: 'month', label: '−30 d', aria: 'Ir a hace 30 días' },
  { id: 'start', label: 'Inicio', aria: 'Ir al inicio de la misión' },
];

export function presetDay(id: JumpPreset, today: DayKey, start: DayKey): DayKey {
  switch (id) {
    case 'today':
      return today;
    case 'yesterday':
      return addDays(today, -1);
    case 'week':
      return addDays(today, -7);
    case 'month':
      return addDays(today, -30);
    case 'start':
      return start;
  }
}

export const clampDay = (d: DayKey, min: DayKey, max: DayKey): DayKey => (d < min ? min : d > max ? max : d);

/** Un día más o menos; null si se sale de [min, max]. */
export function stepDay(d: DayKey, n: number, min: DayKey, max: DayKey): DayKey | null {
  const next = addDays(d, n);
  return next < min || next > max ? null : next;
}

const z = (n: number) => String(n).padStart(2, '0');
const key = (y: number, m: number, d: number) => `${y}-${z(m)}-${z(d)}`;
/** fecha real (descarta 31/02) */
function valid(y: number, m: number, d: number): DayKey | null {
  if (m < 1 || m > 12 || d < 1 || d > 31 || y < 1900 || y > 2999) return null;
  const k = key(y, m, d);
  const dt = parseDayKey(k);
  return dt.getMonth() + 1 === m && dt.getDate() === d ? k : null;
}

const fold = (s: string) => s.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim();

export const JUMP_HINT = 'Probá «ayer», «3/11», «hace 10» o «lunes».';

export type JumpParse = { day: DayKey } | { error: string };

/**
 * Lee una fecha escrita a mano, siempre hacia atrás desde hoy:
 * «hoy», «ayer», «anteayer» · «hace 10», «-10», «10d» (días atrás) · «lunes» (el último) ·
 * «15» (día del mes; si todavía no llegó, el del mes pasado) · «3/11», «3-11-26», «3.11.2026» · «2026-11-03».
 */
export function parseJump(raw: string, today: DayKey): JumpParse {
  const s = fold(raw).replace(/^el\s+/, '');
  if (!s) return { error: 'Escribí una fecha. ' + JUMP_HINT };
  if (s === 'hoy') return { day: today };
  if (s === 'ayer') return { day: addDays(today, -1) };
  if (s === 'anteayer') return { day: addDays(today, -2) };

  let m = /^(?:hace\s*|-\s*)(\d{1,4})(?:\s*(?:d|dias?))?$/.exec(s) ?? /^(\d{1,4})\s*(?:d|dias?)$/.exec(s);
  if (m) return { day: addDays(today, -Number(m[1])) };

  const wd = WEEKDAY_NAMES.map(fold).indexOf(s);
  if (wd >= 0) {
    const todayWd = (parseDayKey(today).getDay() + 6) % 7;
    return { day: addDays(today, -((todayWd - wd + 7) % 7)) };
  }

  const ty = Number(today.slice(0, 4));
  const tm = Number(today.slice(5, 7));
  m = /^(\d{1,2})$/.exec(s);
  if (m) {
    const d = Number(m[1]);
    const here = valid(ty, tm, d);
    if (here && here <= today) return { day: here };
    const [py, pm] = tm === 1 ? [ty - 1, 12] : [ty, tm - 1];
    const prev = valid(py, pm, d);
    return prev ? { day: prev } : { error: `El día ${d} no existe en el mes pasado.` };
  }

  m = /^(\d{4})-(\d{1,2})-(\d{1,2})$/.exec(s);
  if (m) {
    const k = valid(Number(m[1]), Number(m[2]), Number(m[3]));
    return k ? { day: k } : { error: 'Esa fecha no existe.' };
  }

  m = /^(\d{1,2})[/.-](\d{1,2})(?:[/.-](\d{2}|\d{4}))?$/.exec(s);
  if (m) {
    const d = Number(m[1]);
    const mo = Number(m[2]);
    if (m[3]) {
      const y = m[3].length === 2 ? 2000 + Number(m[3]) : Number(m[3]);
      const k = valid(y, mo, d);
      return k ? { day: k } : { error: 'Esa fecha no existe.' };
    }
    // sin año: la más reciente que no sea futura
    const k = valid(ty, mo, d);
    if (k && k <= today) return { day: k };
    const k2 = valid(ty - 1, mo, d);
    return k2 ? { day: k2 } : { error: 'Esa fecha no existe.' };
  }

  return { error: 'No entendí la fecha. ' + JUMP_HINT };
}

/** Fecha leída y dentro de lo que hay registrado; si no, el motivo. */
export function resolveJump(raw: string, today: DayKey, min: DayKey): JumpParse {
  const r = parseJump(raw, today);
  if ('error' in r) return r;
  if (r.day > today) return { error: 'Fecha futura: el calendario no adivina.' };
  if (r.day < min) return { error: `Antes de tus registros: arrancan el ${Number(min.slice(8))}/${Number(min.slice(5, 7))}/${min.slice(0, 4)}.` };
  return r;
}
