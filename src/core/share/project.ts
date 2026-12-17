export interface Box {
  x: number;
  y: number;
  w: number;
  h: number;
}

export interface XY {
  x: number;
  y: number;
}

/** Proyecta lat/lon a una caja conservando proporciones (equirectangular con cos(lat)). */
export function fitRoute(points: readonly { lat: number; lon: number }[], box: Box, pad = 0): XY[] {
  if (!points.length) return [];
  const lat0 = points.reduce((a, p) => a + p.lat, 0) / points.length;
  const k = Math.cos((lat0 * Math.PI) / 180);
  const xs = points.map((p) => p.lon * k);
  const ys = points.map((p) => p.lat);
  const minX = Math.min(...xs);
  const maxX = Math.max(...xs);
  const minY = Math.min(...ys);
  const maxY = Math.max(...ys);
  const w = box.w - pad * 2;
  const h = box.h - pad * 2;
  const dx = maxX - minX;
  const dy = maxY - minY;
  const EPS = 1e-12;
  const scale = dx < EPS && dy < EPS ? 1 : Math.min(dx > EPS ? w / dx : Infinity, dy > EPS ? h / dy : Infinity);
  const ox = box.x + pad + (w - dx * scale) / 2;
  const oy = box.y + pad + (h - dy * scale) / 2;
  return points.map((_, i) => ({ x: ox + (xs[i]! - minX) * scale, y: oy + (maxY - ys[i]!) * scale }));
}

/** Escala una serie (x arbitrario, y valor) a la caja. Y invertido (mayor arriba). */
export function fitSeries(pts: readonly { x: number; y: number }[], box: Box, yMin: number, yMax: number, xMin: number, xMax: number): XY[] {
  const sx = box.w / Math.max(1e-9, xMax - xMin);
  const sy = box.h / Math.max(1e-9, yMax - yMin);
  return pts.map((p) => ({ x: box.x + (p.x - xMin) * sx, y: box.y + box.h - (p.y - yMin) * sy }));
}
