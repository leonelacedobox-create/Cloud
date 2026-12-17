/**
 * Combinar un respaldo con lo que ya hay en el teléfono, sin perder nada de ninguno de los dos.
 * Solo se combina historial; perfil, ajustes e interfaz quedan los del teléfono.
 * Funciones puras y estructurales (no conocen los stores).
 */

/** Unión por clave; en conflicto decide `pick(actual, entrante)` (por defecto, gana lo actual). */
export function unionBy<T>(cur: readonly T[], inc: readonly T[], key: (t: T) => string, pick: (a: T, b: T) => T = (a) => a): T[] {
  const m = new Map<string, T>();
  for (const t of cur) m.set(key(t), t);
  for (const t of inc) {
    const k = key(t);
    const a = m.get(k);
    m.set(k, a === undefined ? t : pick(a, t));
  }
  return [...m.values()];
}

const byStr = <T>(f: (t: T) => string) => (a: T, b: T) => (f(a) < f(b) ? -1 : f(a) > f(b) ? 1 : 0);

/** Pesajes: uno por día; si los dos tienen el mismo día, gana el registro más reciente. */
export const mergeWeights = <T extends { date: string; ts: number }>(cur: readonly T[], inc: readonly T[]): T[] =>
  unionBy(cur, inc, (e) => e.date, (a, b) => (b.ts > a.ts ? b : a)).sort(byStr((e) => e.date));

/** Carreras, series de fuerza, atajos: por id. */
export const mergeById = <T extends { id: string }>(cur: readonly T[], inc: readonly T[], order?: (a: T, b: T) => number): T[] => {
  const out = unionBy(cur, inc, (e) => e.id);
  return order ? out.sort(order) : out;
};

interface DayLike {
  food: readonly { id: string; ts: number }[];
  waterMl: number;
  sleepH: number | null;
  checks: Record<string, boolean>;
  note?: string;
  steps?: number;
  intensity?: string;
  sleepQ?: number;
  recovery?: unknown;
}

/** Un día registrado en los dos: comidas sumadas por id, el agua y los pasos mayores, el sueño de cualquiera, marcas de ambos. */
export function mergeDay<D extends DayLike>(a: D, b: D): D {
  const checks: Record<string, boolean> = { ...b.checks };
  for (const [k, v] of Object.entries(a.checks)) checks[k] = v || checks[k] === true;
  return {
    ...a,
    food: unionBy(a.food, b.food, (f) => f.id).sort((x, y) => x.ts - y.ts),
    waterMl: Math.max(a.waterMl, b.waterMl),
    sleepH: a.sleepH ?? b.sleepH,
    checks,
    ...((a.note ?? b.note) ? { note: a.note ?? b.note } : {}),
    ...((a.steps ?? b.steps) ? { steps: Math.max(a.steps ?? 0, b.steps ?? 0) } : {}),
    ...((a.intensity ?? b.intensity) ? { intensity: a.intensity ?? b.intensity } : {}),
    ...((a.sleepQ ?? b.sleepQ) ? { sleepQ: a.sleepQ ?? b.sleepQ } : {}),
    ...((a.recovery ?? b.recovery) ? { recovery: a.recovery ?? b.recovery } : {}),
  };
}

export function mergeDays<D extends DayLike>(cur: Readonly<Record<string, D>>, inc: Readonly<Record<string, D>>): Record<string, D> {
  const out: Record<string, D> = { ...inc };
  for (const [k, a] of Object.entries(cur)) {
    const b = out[k];
    out[k] = b ? mergeDay(a, b) : a;
  }
  return out;
}

/** Veredictos de días cerrados: los del teléfono mandan; el respaldo completa los que faltan. */
export const mergeRecord = <V>(cur: Readonly<Record<string, V>>, inc: Readonly<Record<string, V>>): Record<string, V> => ({ ...inc, ...cur });

/** Antojos: bitácora unida por momento; el protocolo en curso es el del teléfono. */
export const mergeCravings = <L extends { ts: number }, S extends { active: number | null; log: readonly L[] }>(cur: S, inc: S): S => ({
  ...cur,
  log: unionBy(cur.log, inc.log, (l) => String(l.ts)).sort((a, b) => a.ts - b.ts),
});

/** Frases propias: unión por categoría sin duplicar; modo y lema del teléfono. */
export function mergePhrases<S extends { mine: Record<string, readonly string[]>; off?: readonly string[]; mode: string; motto: string }>(cur: S, inc: S): S {
  const mine: Record<string, string[]> = {};
  for (const k of new Set([...Object.keys(cur.mine), ...Object.keys(inc.mine)])) {
    mine[k] = unionBy(cur.mine[k] ?? [], inc.mine[k] ?? [], (s) => s.toLowerCase());
  }
  const off = cur.off || inc.off ? { off: unionBy(cur.off ?? [], inc.off ?? [], (s) => s) } : {};
  return { ...cur, mine, ...off, motto: cur.motto || inc.motto };
}

interface PhotoLike {
  date: string;
}
/** Fotos: el día 1 más viejo, la actual más nueva, el avatar y el banner del teléfono si tiene. */
export function mergePhotos<P extends PhotoLike, S extends { avatar: string | null; day1: P | null; current: P | null; banner?: string | null }>(cur: S, inc: S): S {
  const older = (a: P | null, b: P | null) => (!a ? b : !b ? a : b.date < a.date ? b : a);
  const newer = (a: P | null, b: P | null) => (!a ? b : !b ? a : b.date > a.date ? b : a);
  const banner = cur.banner ?? inc.banner;
  return { ...cur, avatar: cur.avatar ?? inc.avatar, day1: older(cur.day1, inc.day1), current: newer(cur.current, inc.current), ...(banner !== undefined ? { banner } : {}) };
}
