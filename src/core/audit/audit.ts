import { simIssues } from '@/core/sim/clean';
import type { DayKey } from '@/core/time/dates';
import { dec, int } from '@/core/format/number';

/** Límites de lo posible. Fuera de esto es un error de carga, de reloj o de GPS. */
export const AUDIT = {
  kgMin: 30,
  kgMax: 350,
  kcalMax: 10_000,
  waterMax: 10_000,
  sleepMax: 16,
  /** más rápido que 2:00/km sostenido en ≥1 km no es una persona corriendo */
  paceMinS: 120,
  /** tolerancia de reloj para «futuro» */
  skewMs: 10 * 60_000,
  /** una serie de fuerza: 500 reps o 30 min de plancha como mucho */
  setMax: 1800,
  /** una sesión guiada (rutina, HIIT, descanso activo) de más de 4 h es un error */
  sessionMaxS: 4 * 3600,
  sessionKcalMax: 3000,
} as const;

export type AuditStore = 'profile' | 'weights' | 'runs' | 'days' | 'measures' | 'strength' | 'workouts' | 'caffeine' | 'pains' | 'gallery' | 'ledger';

export interface AuditIssue {
  store: AuditStore;
  /** id o fecha del registro */
  ref: string;
  /** subclave (comida dentro de un día) */
  sub?: string;
  problem: string;
  /** cómo se repara: quitar el registro, recortar el valor, o a mano */
  fix: 'remove' | 'clamp' | 'manual';
  /** sim = registro generado por el modo simulación que quedó mezclado con datos reales */
  kind?: 'sim';
}

export interface AuditInput {
  profile: { startWeight: number; targetWeight: number; startDate: string; deadline: DayKey } | null;
  weights: readonly { date: DayKey; kg: number; ts: number }[];
  runs: readonly { id: string; date: DayKey; startedAt: number; endedAt: number; durationMs: number; distanceM: number }[];
  days: Readonly<Record<DayKey, { food: readonly { id: string; ts: number; kcal: number; label?: string }[]; waterMl: number; sleepH: number | null; steps?: number }>>;
  measures: readonly { date: DayKey }[];
  strength: readonly { id: string; date: DayKey; ts: number; amount: number }[];
  workouts?: readonly { id: string; date: DayKey; ts: number; totalS: number; kcal: number; label: string }[];
  caffeine?: readonly { id: string; date: DayKey; ts: number; mg: number }[];
  pains?: readonly { id: string; date: DayKey; ts: number }[];
  gallery?: readonly { id: string; date: DayKey; ts: number }[];
  ledger: Readonly<Record<DayKey, unknown>>;
}

const n1 = (v: number) => dec(v);

/**
 * Revisión de integridad: fechas futuras y valores imposibles en todo lo guardado, y datos de prueba mezclados
 * (salvo en modo simulación, donde son lo esperable). Pura.
 */
export function auditData(i: AuditInput, today: DayKey, now: number, o: { sim?: boolean } = {}): AuditIssue[] {
  const out: AuditIssue[] = o.sim ? [] : simIssues(i);
  const future = (d: DayKey) => d > today;
  const futureTs = (t: number) => t > now + AUDIT.skewMs;

  if (i.profile) {
    const p = i.profile;
    if (!(p.targetWeight < p.startWeight)) out.push({ store: 'profile', ref: 'meta', problem: 'La meta no es menor que el peso inicial', fix: 'manual' });
    if (p.deadline < p.startDate.slice(0, 10)) out.push({ store: 'profile', ref: 'fecha', problem: 'La fecha límite es anterior al arranque', fix: 'manual' });
  }
  for (const w of i.weights) {
    if (future(w.date)) out.push({ store: 'weights', ref: w.date, problem: `Pesaje con fecha futura (${w.date})`, fix: 'remove' });
    else if (!(w.kg >= AUDIT.kgMin && w.kg <= AUDIT.kgMax)) out.push({ store: 'weights', ref: w.date, problem: `Peso imposible: ${n1(w.kg)} kg`, fix: 'remove' });
  }
  for (const r of i.runs) {
    const pace = r.distanceM > 0 ? r.durationMs / 1000 / (r.distanceM / 1000) : Infinity;
    if (future(r.date) || futureTs(r.startedAt)) out.push({ store: 'runs', ref: r.id, problem: `Carrera con fecha futura (${r.date})`, fix: 'remove' });
    else if (!(r.distanceM >= 0) || !(r.durationMs > 0) || r.endedAt < r.startedAt) out.push({ store: 'runs', ref: r.id, problem: `Carrera del ${r.date} con distancia o tiempo inválidos`, fix: 'remove' });
    else if (r.distanceM >= 1000 && pace < AUDIT.paceMinS) out.push({ store: 'runs', ref: r.id, problem: `Carrera del ${r.date}: ritmo imposible (${int(pace)} s/km)`, fix: 'remove' });
  }
  for (const [day, d] of Object.entries(i.days)) {
    if (future(day)) {
      if (d.food.length || d.waterMl || d.sleepH || d.steps) out.push({ store: 'days', ref: day, problem: `Registros en un día futuro (${day})`, fix: 'remove' });
      continue;
    }
    for (const f of d.food)
      if (!(f.kcal > 0 && f.kcal <= AUDIT.kcalMax)) out.push({ store: 'days', ref: day, sub: f.id, problem: `Comida imposible el ${day}: ${f.kcal} kcal${f.label ? ` (${f.label})` : ''}`, fix: 'remove' });
    if (d.waterMl > AUDIT.waterMax || d.waterMl < 0) out.push({ store: 'days', ref: day, sub: 'water', problem: `Agua imposible el ${day}: ${d.waterMl} ml`, fix: 'clamp' });
    if (d.sleepH !== null && (d.sleepH > AUDIT.sleepMax || d.sleepH < 0)) out.push({ store: 'days', ref: day, sub: 'sleep', problem: `Sueño imposible el ${day}: ${d.sleepH} h`, fix: 'clamp' });
  }
  for (const m of i.measures) if (future(m.date)) out.push({ store: 'measures', ref: m.date, problem: `Medidas con fecha futura (${m.date})`, fix: 'remove' });
  for (const s of i.strength) {
    if (future(s.date) || futureTs(s.ts)) out.push({ store: 'strength', ref: s.id, problem: `Serie de fuerza con fecha futura (${s.date})`, fix: 'remove' });
    else if (!(s.amount > 0)) out.push({ store: 'strength', ref: s.id, problem: `Serie de fuerza del ${s.date} sin repeticiones`, fix: 'remove' });
    else if (s.amount > AUDIT.setMax) out.push({ store: 'strength', ref: s.id, problem: `Serie de fuerza imposible el ${s.date}: ${s.amount}`, fix: 'remove' });
  }
  for (const w of i.workouts ?? []) {
    if (future(w.date) || futureTs(w.ts)) out.push({ store: 'workouts', ref: w.id, problem: `Sesión con fecha futura (${w.date})`, fix: 'remove' });
    else if (w.totalS > AUDIT.sessionMaxS) out.push({ store: 'workouts', ref: w.id, problem: `${w.label} del ${w.date}: ${n1(w.totalS / 3600)} h, imposible`, fix: 'remove' });
    else if (!(w.kcal >= 0 && w.kcal <= AUDIT.sessionKcalMax)) out.push({ store: 'workouts', ref: w.id, problem: `${w.label} del ${w.date}: ${int(w.kcal)} kcal, imposible`, fix: 'remove' });
  }
  for (const c of i.caffeine ?? []) if (future(c.date) || futureTs(c.ts)) out.push({ store: 'caffeine', ref: c.id, problem: `Cafeína con fecha futura (${c.date})`, fix: 'remove' });
  for (const c of i.pains ?? []) if (future(c.date) || futureTs(c.ts)) out.push({ store: 'pains', ref: c.id, problem: `Dolor con fecha futura (${c.date})`, fix: 'remove' });
  for (const c of i.gallery ?? []) if (future(c.date) || futureTs(c.ts)) out.push({ store: 'gallery', ref: c.id, problem: `Foto con fecha futura (${c.date})`, fix: 'remove' });
  for (const day of Object.keys(i.ledger)) if (day >= today) out.push({ store: 'ledger', ref: day, problem: `Día juzgado antes de terminar (${day})`, fix: 'remove' });
  return out;
}

export const fixable = (xs: readonly AuditIssue[]) => xs.filter((x) => x.fix !== 'manual');

/** Aplica las reparaciones sobre copias de los datos (quitar o recortar). Devuelve sólo lo que cambió. */
export function repair<I extends AuditInput>(i: I, issues: readonly AuditIssue[]): Partial<Omit<I, 'profile'>> {
  const out: Partial<Omit<I, 'profile'>> = {};
  const by = (s: AuditStore) => issues.filter((x) => x.store === s && x.fix !== 'manual');
  const w = by('weights');
  if (w.length) out.weights = i.weights.filter((x) => !w.some((k) => k.ref === x.date)) as I['weights'];
  const r = by('runs');
  if (r.length) out.runs = i.runs.filter((x) => !r.some((k) => k.ref === x.id)) as I['runs'];
  const m = by('measures');
  if (m.length) out.measures = i.measures.filter((x) => !m.some((k) => k.ref === x.date)) as I['measures'];
  const st = by('strength');
  if (st.length) out.strength = i.strength.filter((x) => !st.some((k) => k.ref === x.id)) as I['strength'];
  const wk = by('workouts');
  if (wk.length && i.workouts) out.workouts = i.workouts.filter((x) => !wk.some((k) => k.ref === x.id)) as I['workouts'];
  const cf = by('caffeine');
  if (cf.length && i.caffeine) out.caffeine = i.caffeine.filter((x) => !cf.some((k) => k.ref === x.id)) as I['caffeine'];
  const pn = by('pains');
  if (pn.length && i.pains) out.pains = i.pains.filter((x) => !pn.some((k) => k.ref === x.id)) as I['pains'];
  const gl = by('gallery');
  if (gl.length && i.gallery) out.gallery = i.gallery.filter((x) => !gl.some((k) => k.ref === x.id)) as I['gallery'];
  const l = by('ledger');
  if (l.length) out.ledger = Object.fromEntries(Object.entries(i.ledger).filter(([k]) => !l.some((x) => x.ref === k))) as I['ledger'];
  const d = by('days');
  if (d.length) {
    const days: Record<string, AuditInput['days'][string]> = {};
    for (const [k, v] of Object.entries(i.days)) {
      const mine = d.filter((x) => x.ref === k);
      if (mine.some((x) => !x.sub)) continue;
      if (!mine.length) {
        days[k] = v;
        continue;
      }
      const bad = new Set(mine.map((x) => x.sub));
      days[k] = {
        ...v,
        food: v.food.filter((f) => !bad.has(f.id)),
        waterMl: bad.has('water') ? Math.min(AUDIT.waterMax, Math.max(0, v.waterMl)) : v.waterMl,
        sleepH: bad.has('sleep') && v.sleepH !== null ? Math.min(AUDIT.sleepMax, Math.max(0, v.sleepH)) : v.sleepH,
      };
    }
    out.days = days as unknown as I['days'];
  }
  return out;
}
