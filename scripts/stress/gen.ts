// Genera una misión de estrés con el código real de la app y la escribe como semilla de localStorage.
// uso (desde la raíz del repo): npx tsx scripts/stress/gen.ts 500 600 /tmp/s500.json
import { writeFileSync } from 'node:fs';
import { encodeRoute, bestEffortMs, type RunRecord } from '@/core/run/record';
import { computeSplits } from '@/core/run/splits';
import type { TrackPoint } from '@/core/run/engine';
import { haversine } from '@/core/gps/geo';

const RUNS = +(process.argv[2] ?? 500);
const DAYS = +(process.argv[3] ?? 600);
const OUT = process.argv[4] ?? 'stress.json';
let seed = 11;
const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
const z = (n: number) => String(n).padStart(2, '0');
const dk = (d: Date) => `${d.getFullYear()}-${z(d.getMonth() + 1)}-${z(d.getDate())}`;
const now = Date.now();
const back = (n: number) => dk(new Date(now - n * 864e5));

const START = 104;
const TARGET = 82;
const kgAt = (n: number) => START - ((START - 88) * (DAYS - n)) / DAYS + Math.sin(n / 4) * 0.4;

// pesajes diarios
const weights = [];
for (let n = DAYS; n >= 0; n--) weights.push({ date: back(n), kg: +kgAt(n).toFixed(1), ts: now - n * 864e5 });

// carreras con GPS: ~1 punto cada 2 s, ruido de 2 m, una pausa a mitad
function route(km: number, paceS: number, t0: number): TrackPoint[] {
  const pts: TrackPoint[] = [];
  let lat = -34.6 + rnd() * 0.05;
  let lon = -58.45 + rnd() * 0.05;
  let dir = rnd() * Math.PI * 2;
  const step = (2 / paceS) * 1000; // m cada 2 s
  let d = 0;
  let e = 0;
  let s = 0;
  const half = (km * 1000) / 2;
  while (d < km * 1000) {
    dir += (rnd() - 0.5) * 0.15;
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

const runs: RunRecord[] = [];
let raw = 0;
for (let i = 0; i < RUNS; i++) {
  const n = Math.round((DAYS * (RUNS - i)) / RUNS);
  const kg = kgAt(n);
  const km = 4 + rnd() * 9;
  const pace = 300 + rnd() * 90 - (DAYS - n) / 30;
  const t0 = now - n * 864e5 - 3 * 3600e3;
  const pts = route(km, pace, t0);
  raw += pts.length;
  const last = pts[pts.length - 1]!;
  runs.push({
    id: `s${i}`,
    date: back(n),
    startedAt: t0,
    endedAt: t0 + last.e + 60_000,
    durationMs: last.e,
    distanceM: last.d,
    kcal: Math.round(kg * (last.d / 1000) * 1.036),
    avgPaceS: last.e / 1000 / (last.d / 1000),
    maxSpeedMs: 4.6,
    splitsMs: computeSplits(pts).map((x) => Math.round(x.durationMs)),
    best1kMs: bestEffortMs(pts, 1000),
    best5kMs: bestEffortMs(pts, 5000),
    route: encodeRoute(pts),
    source: 'gps',
    kg: +kg.toFixed(1),
    goal: null,
    targetPaceS: null,
    intervals: null,
  });
}

// días: 3–6 comidas con macros, agua, sueño, checks
const FOODS = ['Huevos', 'Pollo', 'Ensalada', 'Yogur', 'Arroz', 'Carne', 'Fruta', 'Atún', 'Avena', 'Queso'];
const days: Record<string, unknown> = {};
for (let n = DAYS; n >= 0; n--) {
  const k = 3 + Math.floor(rnd() * 4);
  days[back(n)] = {
    food: Array.from({ length: k }, (_, j) => ({ id: `f${n}-${j}`, ts: now - n * 864e5 + j * 3 * 3600e3, kcal: 200 + Math.round(rnd() * 500), label: FOODS[Math.floor(rnd() * FOODS.length)], p: Math.round(rnd() * 40), c: Math.round(rnd() * 60), f: Math.round(rnd() * 25) })),
    waterMl: 1500 + Math.round(rnd() * 6) * 250,
    sleepH: 5 + Math.round(rnd() * 6) / 2,
    checks: { steps: rnd() > 0.3 },
  };
}

// fuerza: 4 series en la mitad de los días
const strength = [];
const EX = ['pushups', 'situps', 'squats', 'plank'] as const;
for (let n = DAYS; n >= 0; n -= 2) for (let j = 0; j < 4; j++) strength.push({ id: `x${n}-${j}`, date: back(n), ts: now - n * 864e5 + j * 60e3, ex: EX[j]!, amount: 20 + Math.round(rnd() * 20), kcal: 8 });

const start = new Date(now - DAYS * 864e5);
const seedOut = {
  'dos:profile': { v: 2, data: { startWeight: START, targetWeight: TARGET, startDate: start.toISOString(), deadline: back(-90), createdAt: start.toISOString(), bio: { sex: 'm', birthYear: 1988, heightCm: 180, activity: 'sedentario' } } },
  'dos:weights': { v: 1, data: weights },
  'dos:runs': { v: 1, data: runs },
  'dos:days': { v: 1, data: days },
  'dos:strength': { v: 1, data: strength },
  'dos:ui': { v: 1, data: { tab: 'hud', lastBackup: new Date().toISOString(), installDismissed: true, historyView: 'runs' } },
};
writeFileSync(OUT, JSON.stringify(seedOut));
const sizes = Object.fromEntries(Object.entries(seedOut).map(([k, v]) => [k, JSON.stringify(v).length]));
const pts = runs.reduce((a, r) => a + r.route.reduce((b, s) => b + s.length, 0), 0);
console.log(JSON.stringify({ runs: RUNS, days: DAYS, rawPoints: raw, routeChars: pts, sizesKB: Object.fromEntries(Object.entries(sizes).map(([k, v]) => [k, +((v * 2) / 1024).toFixed(0)])), totalMB: +((Object.values(sizes).reduce((a, b) => a + b, 0) * 2) / 1048576).toFixed(2) }));
