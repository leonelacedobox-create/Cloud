import { haversine } from '@/core/gps/geo';
import { bestEffortMs, encodeRoute, type RunRecord } from '@/core/run/record';
import type { TrackPoint } from '@/core/run/engine';
import { computeSplits } from '@/core/run/splits';
import { addDays, type DayKey } from '@/core/time/dates';

/** Todo lo generado lleva este prefijo en el id: así se reconoce como dato de prueba (y se limpia) siempre. */
export const SIM_ID = 'sim-';
export const isSimId = (id: unknown): boolean => typeof id === 'string' && id.startsWith(SIM_ID);

/** Días de campaña simulada. */
export const SIM_DAYS = 42;

/** Generador pseudoaleatorio con semilla (mismo día + misma semilla = mismos datos). */
export function prng(seed: number) {
  let s = Math.abs(Math.floor(seed)) % 2147483647 || 1;
  return () => (s = (s * 16807) % 2147483647) / 2147483647;
}

/** Hora local de un día: `localMs('2026-12-17', 7.5)` = 07:30 de ese día. */
export function localMs(day: DayKey, hour: number): number {
  const [y, m, d] = day.split('-').map(Number) as [number, number, number];
  return new Date(y, m - 1, d, Math.floor(hour), Math.round((hour % 1) * 60)).getTime();
}

interface SimData {
  profile: unknown;
  weights: unknown[];
  runs: RunRecord[];
  days: Record<DayKey, unknown>;
  strength: unknown[];
  workouts: unknown[];
  measures: unknown[];
  caffeine: unknown[];
  pains: unknown[];
  cravings: { active: null; log: unknown[] };
}

const FOODS: [string, number, number, number, number][] = [
  // nombre, kcal, p, c, g
  ['Huevos revueltos', 220, 14, 2, 16],
  ['Avena con banana', 310, 9, 55, 6],
  ['Pollo con ensalada', 420, 45, 12, 18],
  ['Yogur con granola', 230, 12, 30, 6],
  ['Atún con arroz', 480, 35, 60, 8],
  ['Bife con calabaza', 520, 48, 20, 26],
  ['Mate cocido con tostadas', 180, 5, 32, 3],
  ['Fruta', 90, 1, 22, 0],
  ['Merluza con puré', 410, 36, 38, 10],
];
const JUNK: [string, number][] = [
  ['Pizza (3 porciones)', 870],
  ['Hamburguesa con papas', 1100],
  ['Facturas', 560],
  ['Alfajor', 250],
];

/** Recorrido GPS creíble: un punto cada 2 s, ruido de un par de metros y una pausa a mitad. */
function route(rnd: () => number, km: number, paceS: number, t0: number): TrackPoint[] {
  const pts: TrackPoint[] = [];
  let lat = -34.58 + rnd() * 0.04;
  let lon = -58.44 + rnd() * 0.04;
  let dir = rnd() * Math.PI * 2;
  const step = (2 / paceS) * 1000;
  let d = 0;
  let e = 0;
  let s = 0;
  const half = (km * 1000) / 2;
  while (d < km * 1000) {
    dir += (rnd() - 0.5) * 0.18;
    const m = step * (0.9 + rnd() * 0.2);
    const nlat = lat + (Math.cos(dir) * m) / 111320 + (rnd() - 0.5) * 2e-5;
    const nlon = lon + (Math.sin(dir) * m) / (111320 * Math.cos((lat * Math.PI) / 180)) + (rnd() - 0.5) * 2e-5;
    if (pts.length) d += haversine({ lat, lon }, { lat: nlat, lon: nlon });
    lat = nlat;
    lon = nlon;
    e += 2000;
    if (s === 0 && d > half) s = 1;
    pts.push({ lat, lon, t: t0 + e, e, d, s });
  }
  return pts;
}

/**
 * Campaña de prueba de SIM_DAYS días que termina hoy: pesajes con tendencia a la baja y ruido, comidas (con días
 * fallados y chatarra), agua, sueño, carreras GPS y manuales con splits y rutas, intervalos, fuerza, sesiones,
 * medidas, cafeína, dolores y antojos. Nada de hoy después de `nowMs`. Determinista con `seed`.
 */
export function generateSim(today: DayKey, nowMs: number, seed = 7, N = SIM_DAYS): SimData {
  const rnd = prng(seed);
  const pick = <T>(l: readonly T[]) => l[Math.floor(rnd() * l.length)]!;
  const start = addDays(today, -N);
  const startKg = 98.4;
  // ~0,135 kg/día; en historias largas (pruebas de estrés) la baja total se limita a 14 kg
  const slope = Math.min(0.135, 14 / N);
  /** avance de la campaña llevado a la escala de 42 días: en historias largas mejora igual, sin ritmos imposibles */
  const prog = (n: number) => ((N - n) * SIM_DAYS) / N;
  const kgAt = (n: number) => startKg - slope * (N - n) + Math.sin(n / 3) * 0.35 + (rnd() - 0.5) * 0.3;
  const day = (n: number) => addDays(today, -n);
  const before = (t: number) => t <= nowMs;

  const profile = {
    startWeight: startKg,
    targetWeight: 86,
    startDate: new Date(localMs(start, 8)).toISOString(),
    deadline: addDays(today, 70),
    createdAt: new Date(localMs(start, 8)).toISOString(),
    bio: { sex: 'm', birthYear: 1990, heightCm: 178, activity: 'sedentario' },
  };

  const weights: unknown[] = [];
  const days: Record<DayKey, unknown> = {};
  const runs: RunRecord[] = [];
  const strength: unknown[] = [];
  const workouts: unknown[] = [];
  const measures: unknown[] = [];
  const caffeine: unknown[] = [];
  const cravings: unknown[] = [];

  for (let n = N; n >= 0; n--) {
    const k = day(n);
    const kg = +kgAt(n).toFixed(1);
    // pesaje casi todos los días, a la mañana
    const wt = localMs(k, 7 + rnd());
    if ((rnd() > 0.15 || n === 0 || n === N) && before(wt)) weights.push({ date: k, kg, ts: wt });

    // comidas: ~1 de cada 7 días se va de mambo
    const bad = n > 0 && rnd() < 0.14;
    const meals = 3 + Math.floor(rnd() * 3);
    const food: unknown[] = [];
    for (let j = 0; j < meals; j++) {
      const ts = localMs(k, 8 + j * 3.5 + rnd());
      if (!before(ts)) break;
      const [label, kcal, p, c, f] = pick(FOODS);
      food.push({ id: `${SIM_ID}f${n}-${j}`, ts, kcal: Math.round(kcal * (0.85 + rnd() * 0.3)), label, p, c, f });
    }
    if (bad) {
      const [label, kcal] = pick(JUNK);
      food.push({ id: `${SIM_ID}j${n}`, ts: localMs(k, 21.5), kcal, label, junk: true });
    }
    const log: Record<string, unknown> = {
      food,
      waterMl: n === 0 ? 750 + Math.round(rnd() * 4) * 250 : 1500 + Math.round(rnd() * 6) * 250,
      sleepH: 5.5 + Math.round(rnd() * 5) / 2,
      checks: { steps: rnd() > 0.3 },
    };
    if (bad && rnd() > 0.4) log.note = 'Cumpleaños de un amigo. Sin excusas: mañana se paga.';
    if (rnd() > 0.5) log.steps = 6000 + Math.round(rnd() * 8000);
    days[k] = log;

    // carreras: lunes, miércoles, viernes y alguna más; nunca hoy (la del día la hace el operador)
    const dow = new Date(localMs(k, 12)).getDay();
    const runDay = n > 0 && ([1, 3, 5].includes(dow) || rnd() < 0.12);
    if (runDay) {
      const i = runs.length;
      const t0 = localMs(k, 18.5 + rnd());
      const manual = i % 7 === 4;
      const km = +(3 + rnd() * 5 + prog(n) / 20).toFixed(2);
      const pace = Math.round(375 - prog(n) * 0.9 + (rnd() - 0.5) * 30);
      const tags = [pick(['asfalto', 'asfalto', 'tierra', 'pista'] as const), ...(rnd() < 0.3 ? [pick(['calor', 'viento', 'noche', 'lluvia'] as const)] : [])];
      if (manual) {
        const ms = Math.round(km * pace * 1000);
        runs.push({
          id: `${SIM_ID}r${i}`, date: k, startedAt: t0, endedAt: t0 + ms, durationMs: ms, distanceM: km * 1000, kcal: Math.round(kg * km * 1.036), avgPaceS: pace,
          maxSpeedMs: 0, splitsMs: [], best1kMs: null, best5kMs: null, route: [], source: 'manual', kg, goal: null, targetPaceS: null, intervals: null, tags: [...tags],
        });
        continue;
      }
      const intervals = i % 6 === 2 ? { workS: 60, restS: 90, rounds: 6 } : null;
      const pts = route(rnd, km, pace, t0);
      const last = pts[pts.length - 1]!;
      runs.push({
        id: `${SIM_ID}r${i}`,
        date: k,
        startedAt: t0,
        endedAt: t0 + last.e + 45_000,
        durationMs: last.e,
        distanceM: Math.round(last.d),
        kcal: Math.round(kg * (last.d / 1000) * 1.036),
        avgPaceS: last.e / 1000 / (last.d / 1000),
        maxSpeedMs: +(1000 / (pace - 40)).toFixed(2),
        splitsMs: computeSplits(pts).map((x) => Math.round(x.durationMs)),
        best1kMs: bestEffortMs(pts, 1000),
        best5kMs: bestEffortMs(pts, 5000),
        route: encodeRoute(pts),
        source: 'gps',
        kg,
        goal: null,
        targetPaceS: null,
        intervals,
        tags: [...tags],
        ...(n === 3 ? { note: 'Salí con viento en contra. Igual se cumplió.' } : {}),
      });
    }

    // fuerza: día por medio, cuatro series
    if (n % 2 === 0 && n > 0) {
      (['pushups', 'situps', 'squats', 'plank'] as const).forEach((ex, j) => {
        strength.push({ id: `${SIM_ID}s${n}-${j}`, date: k, ts: localMs(k, 20 + j / 30), ex, amount: ex === 'plank' ? 45 + Math.round(rnd() * 30) : 20 + Math.round(rnd() * 15), kcal: 8 });
      });
    }
    // sesiones: HIIT o rutina express una vez por semana
    if (n % 7 === 2) {
      const hiit = n % 14 === 2;
      workouts.push({ id: `${SIM_ID}w${n}`, date: k, ts: localMs(k, 7.2), kind: hiit ? 'hiit' : 'express', label: hiit ? 'Tabata' : 'Quema 10', totalS: hiit ? 280 : 600, workS: hiit ? 160 : 500, kcal: hiit ? 45 : 90 });
    }
    // medidas: una por semana, bajando
    if (n % 7 === 0) {
      const w = prog(n);
      measures.push({ date: k, ts: localMs(k, 7.6), waist: +(104 - w * 0.12).toFixed(1), chest: +(110 - w * 0.06).toFixed(1), thigh: +(62 - w * 0.04).toFixed(1), hip: +(108 - w * 0.08).toFixed(1) });
    }
    // cafeína: las últimas dos semanas
    if (n <= 14) {
      const cups = 1 + Math.floor(rnd() * 3);
      for (let j = 0; j < cups; j++) {
        const ts = localMs(k, 8 + j * 4);
        if (before(ts)) caffeine.push({ id: `${SIM_ID}c${n}-${j}`, ts, date: k, mg: j === 2 ? 150 : 95, label: j === 2 ? 'Pre-entreno' : 'Café', ...(j === 2 ? { stim: true } : {}) });
      }
    }
    // antojos: cada tanto, casi siempre resistidos
    if (n % 4 === 1) cravings.push({ ts: localMs(k, 22), outcome: bad ? 'gave' : 'resisted' });
  }

  const pains = [
    { id: `${SIM_ID}p1`, ts: localMs(day(12), 21), date: day(12), zone: 'knee', side: 'r', level: 4, note: 'Bajada fuerte' },
    { id: `${SIM_ID}p2`, ts: localMs(day(9), 21), date: day(9), zone: 'knee', side: 'r', level: 2 },
    { id: `${SIM_ID}p3`, ts: localMs(day(4), 21), date: day(4), zone: 'calf', side: 'l', level: 3 },
  ];

  return { profile, weights, runs, days, strength, workouts, measures, caffeine, pains, cravings: { active: null, log: cravings } };
}
