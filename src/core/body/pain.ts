import { addDays, isDayKey, type DayKey } from '@/core/time/dates';

/** Molestias y dolores: dónde, de qué lado y cuánto (0 = ya no duele, 10 = insoportable). */
export type PainZone = 'foot' | 'ankle' | 'shin' | 'calf' | 'knee' | 'hamstring' | 'quad' | 'hip' | 'back' | 'shoulder' | 'other';
export const PAIN_ZONES: readonly PainZone[] = ['foot', 'ankle', 'shin', 'calf', 'knee', 'hamstring', 'quad', 'hip', 'back', 'shoulder', 'other'];
export const ZONE_LABEL: Record<PainZone, string> = {
  foot: 'Pie',
  ankle: 'Tobillo',
  shin: 'Tibia',
  calf: 'Gemelo',
  knee: 'Rodilla',
  hamstring: 'Isquios',
  quad: 'Cuádriceps',
  hip: 'Cadera',
  back: 'Lumbar',
  shoulder: 'Hombro',
  other: 'Otra',
};
/** Zonas que la carrera castiga: con dolor fuerte acá, no se corre. */
export const RUN_ZONES: ReadonlySet<PainZone> = new Set(['foot', 'ankle', 'shin', 'calf', 'knee', 'hamstring', 'quad', 'hip']);
/** Zonas sin lado. */
export const MIDLINE: ReadonlySet<PainZone> = new Set(['back', 'other']);

export type Side = 'l' | 'r' | 'both';
export const SIDE_LABEL: Record<Side, string> = { l: 'Izq.', r: 'Der.', both: 'Ambos' };

export interface PainEntry {
  id: string;
  ts: number;
  date: DayKey;
  zone: PainZone;
  side?: Side;
  /** 0–10 */
  level: number;
  note?: string;
}

export const isPainZone = (v: unknown): v is PainZone => typeof v === 'string' && (PAIN_ZONES as readonly string[]).includes(v);
const isSide = (v: unknown): v is Side => v === 'l' || v === 'r' || v === 'both';

export function parsePain(v: unknown): PainEntry | null {
  const r = v as Partial<PainEntry> | null;
  if (!r || typeof r.id !== 'string' || typeof r.ts !== 'number' || !Number.isFinite(r.ts) || !isDayKey(r.date) || !isPainZone(r.zone)) return null;
  if (typeof r.level !== 'number' || !Number.isInteger(r.level) || r.level < 0 || r.level > 10) return null;
  return {
    id: r.id,
    ts: r.ts,
    date: r.date,
    zone: r.zone,
    level: r.level,
    ...(isSide(r.side) && !MIDLINE.has(r.zone) ? { side: r.side } : {}),
    ...(typeof r.note === 'string' && r.note.trim() ? { note: r.note.trim().slice(0, 80) } : {}),
  };
}

export const NOTE_MAX = 80;
/** Desde este nivel ya es dolor (debajo, molestia). */
export const PAIN_FROM = 4;
/** Con esto no se entrena la zona. */
export const SEVERE = 7;
/** Días que una zona sigue «activa» desde el último registro. */
export const ACTIVE_DAYS = 3;
/** Registros en los últimos 7 días que la vuelven persistente. */
export const PERSIST_N = 3;

export const levelWord = (l: number) => (l === 0 ? 'Sin dolor' : l < PAIN_FROM ? 'Molestia' : l < SEVERE ? 'Dolor' : 'Dolor fuerte');

/** Clave de zona + lado: la rodilla izquierda y la derecha son dos historias. */
export const zoneKey = (e: Pick<PainEntry, 'zone' | 'side'>) => `${e.zone}${e.side && e.side !== 'both' ? `:${e.side}` : ''}`;
export const zoneName = (e: Pick<PainEntry, 'zone' | 'side'>) => `${ZONE_LABEL[e.zone]}${e.side && e.side !== 'both' ? ` ${e.side === 'l' ? 'izq.' : 'der.'}` : ''}`;

export interface ZoneStatus {
  key: string;
  zone: PainZone;
  side?: Side;
  name: string;
  /** último nivel registrado */
  level: number;
  last: PainEntry;
  /** niveles de los últimos 14 días, viejo → nuevo */
  series: { date: DayKey; level: number }[];
  /** registros con dolor en los últimos 7 días */
  recentN: number;
  trend: 'up' | 'down' | 'flat';
  persistent: boolean;
  severe: boolean;
}

/** Zonas activas (registradas en los últimos 3 días y que todavía duelen), la peor primero. */
export function activeZones(list: readonly PainEntry[], today: DayKey): ZoneStatus[] {
  const from14 = addDays(today, -13);
  const from7 = addDays(today, -6);
  const fromActive = addDays(today, -(ACTIVE_DAYS - 1));
  const by = new Map<string, PainEntry[]>();
  for (const e of list) if (e.date >= from14 && e.date <= today) by.set(zoneKey(e), [...(by.get(zoneKey(e)) ?? []), e]);
  const out: ZoneStatus[] = [];
  for (const [key, es] of by) {
    es.sort((a, b) => a.ts - b.ts);
    const last = es.at(-1)!;
    if (last.date < fromActive || last.level === 0) continue;
    // un valor por día: el último de ese día
    const perDay = new Map<DayKey, number>();
    for (const e of es) perDay.set(e.date, e.level);
    const series = [...perDay].map(([date, level]) => ({ date, level }));
    const recent = series.filter((s) => s.date >= from7 && s.level > 0);
    const first = recent[0]?.level ?? last.level;
    const trend = recent.length >= 2 ? (last.level > first ? 'up' : last.level < first ? 'down' : 'flat') : 'flat';
    out.push({
      key,
      zone: last.zone,
      ...(last.side ? { side: last.side } : {}),
      name: zoneName(last),
      level: last.level,
      last,
      series,
      recentN: recent.length,
      trend,
      persistent: recent.length >= PERSIST_N,
      severe: last.level >= SEVERE,
    });
  }
  return out.sort((a, b) => b.level - a.level || b.last.ts - a.last.ts);
}

/** La orden del día según la peor zona. */
export function painAdvice(z: ZoneStatus): string {
  if (z.severe) return RUN_ZONES.has(z.zone) ? `${z.name} ${z.level}/10: hoy no se corre ni se salta. Si sigue 48 h, al médico.` : `${z.name} ${z.level}/10: no cargues esa zona. Si sigue 48 h, al médico.`;
  if (z.trend === 'up') return `${z.name} va en subida: bajá la carga antes de que te pare.`;
  if (z.persistent) return `${z.name}: ${z.recentN} días con dolor esta semana. Persistente: menos volumen y revisá técnica y calzado.`;
  if (z.level >= PAIN_FROM) return `${z.name} ${z.level}/10: entrená suave y sin impacto en esa zona.`;
  return `${z.name}: molestia leve. Vigilala: si sube, se para.`;
}

/** El peor nivel activo (0 si no hay). */
export const worstPain = (zones: readonly ZoneStatus[]) => zones[0]?.level ?? 0;
/** ¿Hay dolor fuerte en una zona que la carrera castiga? */
export const runBlockedBy = (zones: readonly ZoneStatus[]) => zones.find((z) => z.severe && RUN_ZONES.has(z.zone)) ?? null;
