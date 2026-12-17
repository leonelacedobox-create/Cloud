import type { DayKey } from '@/core/time/dates';
import { dec } from '@/core/format/number';
import { fmtPace } from '@/core/run/format';

/** Forma del parche según la rama: peso, carrera, disciplina, fuerza, registro. */
export type PatchCat = 'peso' | 'carrera' | 'disciplina' | 'fuerza' | 'registro';
export const CAT_LABEL: Record<PatchCat, string> = { peso: 'Peso', carrera: 'Carrera', disciplina: 'Disciplina', fuerza: 'Fuerza', registro: 'Registro' };
export const CAT_ORDER: readonly PatchCat[] = ['peso', 'carrera', 'disciplina', 'fuerza', 'registro'];

export interface PatchDef {
  id: string;
  name: string;
  cat: PatchCat;
  /** texto corto dentro del parche */
  glyph: string;
  /** cómo se gana */
  how: string;
}

export interface PatchInput {
  today: DayKey;
  startKg: number;
  targetKg: number;
  weights: readonly { date: DayKey; kg: number }[];
  runs: readonly { date: DayKey; distanceM: number; startedAt: number; avgPaceS: number | null }[];
  /** veredictos de días cerrados (antes de hoy) */
  ledger: Readonly<Record<DayKey, { status: 'ok' | 'fail' | 'void' }>>;
  strength: readonly { date: DayKey; ex: string; amount: number }[];
  /** fechas de pruebas de esfuerzo válidas */
  tests: readonly DayKey[];
  /** fechas de las fotos de progreso */
  photos: readonly DayKey[];
  /** hora local (0–23,99) de un timestamp; inyectable para tests */
  hourOf?: (ts: number) => number;
}

export interface PatchState {
  def: PatchDef;
  /** día en que se ganó (null = bloqueado) */
  earned: DayKey | null;
  /** avance 0..1 hacia el parche */
  progress: number;
  /** qué falta, legible (vacío si ya está) */
  left: string;
}

export const PATCHES: readonly PatchDef[] = [
  { id: 'kg1', name: 'Primer kilo', cat: 'peso', glyph: '−1', how: 'Bajá 1 kg desde el peso inicial.' },
  { id: 'kg5', name: 'Cinco abajo', cat: 'peso', glyph: '−5', how: 'Bajá 5 kg desde el peso inicial.' },
  { id: 'kg10', name: 'Diez abajo', cat: 'peso', glyph: '−10', how: 'Bajá 10 kg desde el peso inicial.' },
  { id: 'half', name: 'Mitad del camino', cat: 'peso', glyph: '½', how: 'Llegá a la mitad de los kg a bajar.' },
  { id: 'goal', name: 'Objetivo cumplido', cat: 'peso', glyph: 'META', how: 'Pisá el peso objetivo.' },
  { id: 'run5', name: 'Primer 5K', cat: 'carrera', glyph: '5K', how: 'Corré 5 km en una sola salida.' },
  { id: 'run10', name: 'Diez mil', cat: 'carrera', glyph: '10K', how: 'Corré 10 km en una sola salida.' },
  { id: 'run21', name: 'Media maratón', cat: 'carrera', glyph: '21K', how: 'Corré 21,1 km en una sola salida.' },
  { id: 'km100', name: 'Cien kilómetros', cat: 'carrera', glyph: '100', how: 'Juntá 100 km corridos en total.' },
  { id: 'km500', name: 'Quinientos', cat: 'carrera', glyph: '500', how: 'Juntá 500 km corridos en total.' },
  { id: 'pace6', name: 'Bajo seis', cat: 'carrera', glyph: "6'", how: 'Corré 5 km o más a menos de 6:00 /km.' },
  { id: 'dawn', name: 'Madrugador', cat: 'carrera', glyph: 'AM', how: 'Salí a correr 5 veces antes de las 7:00.' },
  { id: 'streak7', name: 'Semana perfecta', cat: 'disciplina', glyph: '7', how: '7 días seguidos cumplidos.' },
  { id: 'streak30', name: 'Mes de hierro', cat: 'disciplina', glyph: '30', how: '30 días seguidos cumplidos.' },
  { id: 'ok100', name: 'Cien días', cat: 'disciplina', glyph: 'C', how: '100 días cumplidos en total (no hace falta seguidos).' },
  { id: 'push100', name: 'Centurión', cat: 'fuerza', glyph: '100', how: '100 flexiones en un mismo día.' },
  { id: 'plank3', name: 'Tabla de acero', cat: 'fuerza', glyph: "3'", how: 'Una plancha de 3 minutos seguidos.' },
  { id: 'reps5k', name: 'Cinco mil', cat: 'fuerza', glyph: '5000', how: '5.000 repeticiones acumuladas (flexiones, abdominales y sentadillas).' },
  { id: 'test', name: 'Bajo prueba', cat: 'registro', glyph: 'VO₂', how: 'Completá una prueba de esfuerzo (1 km o Cooper).' },
  { id: 'photos8', name: 'Diario visual', cat: 'registro', glyph: '▣', how: 'Juntá 8 fotos de progreso.' },
];

const n1 = (v: number) => dec(v);
const frac = (v: number, goal: number) => (goal <= 0 ? 1 : Math.min(1, Math.max(0, v / goal)));
const localHour = (ts: number) => {
  const d = new Date(ts);
  return d.getHours() + d.getMinutes() / 60;
};

/** Primer día en que una cantidad acumulada (en orden de fecha) alcanza `goal`. */
function crossDate<T extends { date: DayKey }>(list: readonly T[], val: (x: T) => number, goal: number): { date: DayKey | null; total: number } {
  let total = 0;
  for (const x of [...list].sort((a, b) => (a.date < b.date ? -1 : a.date > b.date ? 1 : 0))) {
    total += val(x);
    if (total >= goal - 1e-9) return { date: x.date, total };
  }
  return { date: null, total };
}

/** Primer elemento (por fecha) que cumple, o null. */
function firstDate<T extends { date: DayKey }>(list: readonly T[], ok: (x: T) => boolean): DayKey | null {
  let best: DayKey | null = null;
  for (const x of list) if (ok(x) && (best === null || x.date < best)) best = x.date;
  return best;
}

/** Día en que una racha de días 'ok' seguidos llega a `n` por primera vez. 'void' ni suma ni corta. */
function streakDate(ledger: PatchInput['ledger'], today: DayKey, n: number): { date: DayKey | null; best: number } {
  let run = 0;
  let best = 0;
  for (const d of Object.keys(ledger).sort()) {
    if (d >= today) break;
    const s = ledger[d]!.status;
    if (s === 'ok') {
      best = Math.max(best, ++run);
      if (run >= n) return { date: d, best: run };
    } else if (s === 'fail') run = 0;
  }
  return { date: null, best };
}

/** Todos los parches con su estado: ganado (y cuándo) o el avance y lo que falta. */
export function patches(i: PatchInput): PatchState[] {
  const hourOf = i.hourOf ?? localHour;
  const lost = (kg: number) => i.startKg - kg;
  const bestLost = i.weights.reduce((a, w) => Math.max(a, lost(w.kg)), 0);
  const toLose = Math.max(0.1, i.startKg - i.targetKg);
  const longest = i.runs.reduce((a, r) => Math.max(a, r.distanceM), 0);
  const totalKm = i.runs.reduce((a, r) => a + r.distanceM, 0) / 1000;
  const pushByDay = new Map<DayKey, number>();
  for (const s of i.strength) if (s.ex === 'pushups') pushByDay.set(s.date, (pushByDay.get(s.date) ?? 0) + s.amount);
  const pushDays = [...pushByDay].map(([date, amount]) => ({ date, amount }));
  const reps = i.strength.filter((s) => s.ex !== 'plank');

  const out: PatchState[] = [];
  const put = (id: string, earned: DayKey | null, progress: number, left: string) => {
    const def = PATCHES.find((p) => p.id === id)!;
    out.push({ def, earned, progress: earned ? 1 : Math.min(0.99, progress), left: earned ? '' : left });
  };

  for (const [id, kg] of [
    ['kg1', 1],
    ['kg5', 5],
    ['kg10', 10],
  ] as const)
    put(id, firstDate(i.weights, (w) => lost(w.kg) >= kg - 1e-9), frac(bestLost, kg), `Faltan ${n1(Math.max(0, kg - bestLost))} kg`);
  put('half', firstDate(i.weights, (w) => lost(w.kg) >= toLose / 2 - 1e-9), frac(bestLost, toLose / 2), `Faltan ${n1(Math.max(0, toLose / 2 - bestLost))} kg`);
  put('goal', firstDate(i.weights, (w) => w.kg <= i.targetKg + 1e-9), frac(bestLost, toLose), `Faltan ${n1(Math.max(0, toLose - bestLost))} kg`);

  for (const [id, m] of [
    ['run5', 5000],
    ['run10', 10000],
    ['run21', 21097],
  ] as const)
    put(id, firstDate(i.runs, (r) => r.distanceM >= m), frac(longest, m), `Tu máximo: ${n1(longest / 1000)} km`);
  for (const [id, km] of [
    ['km100', 100],
    ['km500', 500],
  ] as const)
    put(id, crossDate(i.runs, (r) => r.distanceM / 1000, km).date, frac(totalKm, km), `Faltan ${Math.ceil(Math.max(0, km - totalKm))} km`);
  const fast = i.runs.filter((r) => r.distanceM >= 5000 && r.avgPaceS !== null && r.avgPaceS > 0);
  const bestPace = fast.reduce((a, r) => Math.min(a, r.avgPaceS!), Infinity);
  put(
    'pace6',
    firstDate(fast, (r) => r.avgPaceS! < 360),
    Number.isFinite(bestPace) ? frac(360, bestPace) : 0,
    Number.isFinite(bestPace) ? `Tu mejor 5K+: ${fmtPace(bestPace)} /km` : 'Sin salidas de 5 km todavía',
  );
  const dawn = i.runs.filter((r) => hourOf(r.startedAt) < 7);
  put('dawn', crossDate(dawn, () => 1, 5).date, frac(dawn.length, 5), `${dawn.length} de 5 salidas`);

  for (const [id, n] of [
    ['streak7', 7],
    ['streak30', 30],
  ] as const) {
    const s = streakDate(i.ledger, i.today, n);
    put(id, s.date, frac(s.best, n), `Mejor racha: ${s.best} de ${n}`);
  }
  const okDays = Object.entries(i.ledger)
    .filter(([d, v]) => d < i.today && v.status === 'ok')
    .map(([date]) => ({ date }));
  put('ok100', crossDate(okDays, () => 1, 100).date, frac(okDays.length, 100), `${okDays.length} de 100 días`);

  const maxPush = pushDays.reduce((a, d) => Math.max(a, d.amount), 0);
  put('push100', firstDate(pushDays, (d) => d.amount >= 100), frac(maxPush, 100), `Tu máximo: ${maxPush} en un día`);
  const maxPlank = i.strength.filter((s) => s.ex === 'plank').reduce((a, s) => Math.max(a, s.amount), 0);
  put('plank3', firstDate(i.strength, (s) => s.ex === 'plank' && s.amount >= 180), frac(maxPlank, 180), `Tu máximo: ${maxPlank} s`);
  const totalReps = reps.reduce((a, s) => a + s.amount, 0);
  put('reps5k', crossDate(reps, (s) => s.amount, 5000).date, frac(totalReps, 5000), `${totalReps} de 5000`);

  const tests = [...i.tests].sort();
  put('test', tests[0] ?? null, 0, 'Sin pruebas todavía');
  const photos = [...i.photos].sort().map((date) => ({ date }));
  put('photos8', crossDate(photos, () => 1, 8).date, frac(photos.length, 8), `${photos.length} de 8 fotos`);
  return out;
}

/** Parches ganados que todavía no se anunciaron. */
export const newPatches = (list: readonly PatchState[], seen: readonly string[]) => list.filter((p) => p.earned && !seen.includes(p.def.id));
