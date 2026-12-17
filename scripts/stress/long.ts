// Historia larga en TODOS los almacenes (C2 0.0.97): el generador real de la simulación estirado a N días.
// uso (desde la raíz del repo): npx tsx scripts/stress/long.ts 1825 /tmp/long5.json
// Las fotos (galería al tope, control, avatar, banner) las agrega scripts/stress/long.cjs con un canvas real.
import { writeFileSync } from 'node:fs';

// lo define Vite al compilar; acá basta cualquier valor (los imports dinámicos corren después)
Object.assign(globalThis, { __APP_VERSION__: 'stress', __APP_CAMPAIGN__: 2 });
const { STORAGE_KEYS } = await import('@/config/app');
const { generateSim } = await import('@/core/sim/generate');
const { dayKey } = await import('@/core/time/dates');

const N = +(process.argv[2] ?? 1825);
const OUT = process.argv[3] ?? 'long.json';
const now = Date.now();
const g = generateSim(dayKey(new Date(now)), now, 7, N);
// sin la marca de simulación: para la app son datos reales del operador
const env = (data: unknown, v = 1) => ({ v, data });
const seed: Record<string, unknown> = {
  [STORAGE_KEYS.profile]: env(g.profile, 2),
  [STORAGE_KEYS.weights]: env(g.weights),
  [STORAGE_KEYS.runs]: env(g.runs),
  [STORAGE_KEYS.days]: env(g.days),
  [STORAGE_KEYS.strength]: env(g.strength),
  [STORAGE_KEYS.workouts]: env(g.workouts),
  [STORAGE_KEYS.measures]: env(g.measures),
  [STORAGE_KEYS.caffeine]: env(g.caffeine),
  [STORAGE_KEYS.pains]: env(g.pains),
  [STORAGE_KEYS.cravings]: env(g.cravings),
};
writeFileSync(OUT, JSON.stringify(seed));
const kb = (v: unknown) => Math.round((JSON.stringify(v).length * 2) / 1024);
const total = Object.values(seed).reduce<number>((t, v) => t + kb(v), 0);
console.log(
  JSON.stringify({
    days: N,
    runs: g.runs.length,
    weights: g.weights.length,
    strength: g.strength.length,
    workouts: g.workouts.length,
    measures: g.measures.length,
    perKB: Object.fromEntries(Object.entries(seed).map(([k, v]) => [k, kb(v)])),
    totalKB: total,
  }),
);
