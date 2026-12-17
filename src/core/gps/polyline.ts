import { haversine, type LatLon } from './geo';

/**
 * Codificación delta estilo Google Polyline generalizada a N dimensiones,
 * cada una con su factor de precisión. ~4–6 bytes por punto.
 */
export function encode(rows: readonly number[][], factors: readonly number[]): string {
  let out = '';
  const prev = factors.map(() => 0);
  for (const row of rows) {
    for (let k = 0; k < factors.length; k++) {
      const v = Math.round(row[k]! * factors[k]!);
      let d = v - prev[k]!;
      prev[k] = v;
      d = d < 0 ? ~(d << 1) : d << 1;
      while (d >= 0x20) {
        out += String.fromCharCode((0x20 | (d & 0x1f)) + 63);
        d >>= 5;
      }
      out += String.fromCharCode(d + 63);
    }
  }
  return out;
}

export function decode(str: string, factors: readonly number[]): number[][] {
  const rows: number[][] = [];
  const prev = factors.map(() => 0);
  let i = 0;
  while (i < str.length) {
    const row: number[] = [];
    for (let k = 0; k < factors.length; k++) {
      let shift = 0;
      let result = 0;
      let b: number;
      do {
        if (i >= str.length) throw new Error('Polyline truncada');
        b = str.charCodeAt(i++) - 63;
        result |= (b & 0x1f) << shift;
        shift += 5;
      } while (b >= 0x20);
      const d = result & 1 ? ~(result >> 1) : result >> 1;
      prev[k] = prev[k]! + d;
      row.push(prev[k]! / factors[k]!);
    }
    rows.push(row);
  }
  return rows;
}

/** Distancia (m) de p al segmento ab, en aproximación plana local. */
function segDist(p: LatLon, a: LatLon, b: LatLon): number {
  const k = Math.cos((a.lat * Math.PI) / 180);
  const ax = a.lon * k, ay = a.lat, bx = b.lon * k, by = b.lat, px = p.lon * k, py = p.lat;
  const dx = bx - ax, dy = by - ay;
  const L2 = dx * dx + dy * dy;
  const t = L2 ? Math.max(0, Math.min(1, ((px - ax) * dx + (py - ay) * dy) / L2)) : 0;
  const proj = { lat: ay + t * dy, lon: (ax + t * dx) / k };
  return haversine(p, proj);
}

/** Douglas-Peucker iterativo: conserva la forma con tolerancia `tolM` metros. */
export function simplify<T extends LatLon>(pts: readonly T[], tolM: number): T[] {
  if (pts.length < 3) return [...pts];
  const keep = new Uint8Array(pts.length);
  keep[0] = keep[pts.length - 1] = 1;
  const stack: [number, number][] = [[0, pts.length - 1]];
  while (stack.length) {
    const [s, e] = stack.pop()!;
    let maxD = 0;
    let idx = -1;
    for (let i = s + 1; i < e; i++) {
      const d = segDist(pts[i]!, pts[s]!, pts[e]!);
      if (d > maxD) {
        maxD = d;
        idx = i;
      }
    }
    if (idx >= 0 && maxD > tolM) {
      keep[idx] = 1;
      stack.push([s, idx], [idx, e]);
    }
  }
  return pts.filter((_, i) => keep[i]);
}
