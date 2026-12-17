// uso (desde el repo): npx tsx scripts/stress/longrun-bench.ts  — costo puro (sin navegador) de 2 h de GPS
import { addFix, currentPace, initialRun, startRun } from '@/core/run/engine';
import { kcalFromTrack } from '@/core/run/calories';
import { computeSplits } from '@/core/run/splits';
import { serializeActive, restoreActive } from '@/core/run/persist';
import { colorByPace, segmentsOf } from '@/components/map/segments';
import { offset } from '@/core/gps/geo';
import type { GeoFix } from '@/core/gps/types';

const SECS = 2 * 3600;
const t0 = 1_766_000_000_000;
const BA = { lat: -34.6037, lon: -58.3816 };
const fixes: GeoFix[] = [];
let north = 0, east = 0;
for (let i = 0; i <= SECS; i++) {
  const v = 2.9 + 0.4 * Math.sin(i / 90);
  const ang = i / 400;
  north += v * Math.cos(ang); east += v * Math.sin(ang);
  const p = offset(BA, north + (Math.random() - 0.5) * 2, east + (Math.random() - 0.5) * 2);
  fixes.push({ lat: p.lat, lon: p.lon, t: t0 + i * 1000, acc: 6, alt: null, speed: v });
}
let s = startRun(initialRun(), t0, { targetPaceS: 330 });
const perFix: number[] = [];
const ta = performance.now();
for (const f of fixes) {
  const a = performance.now();
  s = addFix(s, f);
  currentPace(s.points, 30_000);
  kcalFromTrack(s.points, 90);
  perFix.push(performance.now() - a);
}
const total = performance.now() - ta;
const tail = perFix.slice(-600);
const time = (fn: () => unknown, n = 20) => { fn(); const a = performance.now(); for (let i = 0; i < n; i++) fn(); return +((performance.now() - a) / n).toFixed(2); };
const raw = serializeActive(s, t0 + SECS * 1000);
console.log(JSON.stringify({
  points: s.points.length, km: +(s.distanceM / 1000).toFixed(2), rejected: s.rejected,
  loopMs: Math.round(total), lastMinutePerFixMs: +(tail.reduce((a, b) => a + b, 0) / tail.length).toFixed(3),
  kcalMs: time(() => kcalFromTrack(s.points, 90)),
  serializeMs: time(() => serializeActive(s, t0)), activeChars: raw.length, activeKB_utf16: Math.round(raw.length * 2 / 1024),
  restoreMs: time(() => restoreActive(raw, t0 + SECS * 1000)),
  mapMs: time(() => { segmentsOf(s.points); colorByPace(s.points, 330); }),
  splitsMs: time(() => computeSplits(s.points)),
  heapMB: Math.round(process.memoryUsage().heapUsed / 1048576),
}, null, 1));
