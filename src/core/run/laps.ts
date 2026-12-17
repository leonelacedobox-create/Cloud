/** Marca de vuelta: tiempo activo (ms) y distancia (m) acumulados al tocar «Vuelta». */
export interface Lap {
  e: number;
  d: number;
}

/** Dos toques en menos de esto son un doble toque, no dos vueltas. */
export const LAP_MIN_GAP_MS = 3000;
export const MAX_LAPS = 200;

export function addLap(laps: readonly Lap[], e: number, d: number, minGap = LAP_MIN_GAP_MS): Lap[] {
  const prevE = laps.length ? laps[laps.length - 1]!.e : 0;
  if (e - prevE < minGap || laps.length >= MAX_LAPS) return laps as Lap[];
  return [...laps, { e: Math.round(e), d: Math.round(d * 10) / 10 }];
}

export interface LapRow {
  n: number;
  ms: number;
  m: number;
  /** s/km; null si la vuelta tiene menos de 20 m (cinta, GPS perdido) */
  paceS: number | null;
  /** la última, hasta el final (no marcada) */
  open: boolean;
}

/** Vueltas con duración y distancia de cada una; con `end`, suma la vuelta abierta hasta ahí. */
export function lapRows(laps: readonly Lap[], end?: Lap): LapRow[] {
  const marks = [...laps];
  const rows: LapRow[] = [];
  let prev: Lap = { e: 0, d: 0 };
  const push = (l: Lap, open: boolean) => {
    const ms = l.e - prev.e;
    const m = l.d - prev.d;
    rows.push({ n: rows.length + 1, ms, m, paceS: m >= 20 && ms > 0 ? ms / 1000 / (m / 1000) : null, open });
    prev = l;
  };
  for (const l of marks) push(l, false);
  if (end && laps.length && end.e - prev.e >= 1000) push(end, true);
  return rows;
}

/** Mejor vuelta cerrada (menor ritmo) para resaltar. */
export function bestLap(rows: readonly LapRow[]): number | null {
  let best: LapRow | null = null;
  for (const r of rows) if (!r.open && r.paceS !== null && (best === null || r.paceS < best.paceS!)) best = r;
  return best?.n ?? null;
}

export function isLaps(v: unknown): v is Lap[] {
  return (
    Array.isArray(v) &&
    v.length <= MAX_LAPS &&
    v.every((l) => {
      const r = l as Partial<Lap> | null;
      return !!r && typeof r.e === 'number' && Number.isFinite(r.e) && r.e >= 0 && typeof r.d === 'number' && Number.isFinite(r.d) && r.d >= 0;
    })
  );
}
