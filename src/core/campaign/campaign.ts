import { daysBetween, dayKey } from '@/core/time/dates';

/**
 * Campañas: cada ciclo de 100 micro-versiones (0.0.1 → 0.0.99) es una campaña. La 1 cerró en 0.0.99; la 2 va de
 * 0.0.1 a 1.0.0. El teléfono registra cuándo arrancó cada una (la primera vez que abre una versión de esa campaña).
 * Los datos no se tocan: la fecha es el ancla de lo que se mide «en esta campaña».
 */
export interface CampaignEntry {
  /** número de campaña (1, 2, …) */
  n: number;
  /** ISO del primer arranque con esta campaña */
  startedAt: string;
}

export type CampaignLog = CampaignEntry[];

const validIso = (s: unknown): s is string => typeof s === 'string' && s.length >= 10 && Number.isFinite(Date.parse(s));

/** Por número, la fecha más vieja manda (registrar dos veces o combinar respaldos no la corre). */
function normalize(list: readonly CampaignEntry[]): CampaignLog {
  const by = new Map<number, CampaignEntry>();
  for (const e of list) {
    const prev = by.get(e.n);
    if (!prev || Date.parse(e.startedAt) < Date.parse(prev.startedAt)) by.set(e.n, e);
  }
  return [...by.values()].sort((a, b) => a.n - b.n);
}

export function parseCampaigns(d: unknown): CampaignLog | null {
  if (!Array.isArray(d)) return null;
  const ok = d.filter(
    (e): e is CampaignEntry =>
      !!e && typeof e === 'object' && Number.isInteger((e as CampaignEntry).n) && (e as CampaignEntry).n >= 1 && validIso((e as CampaignEntry).startedAt),
  );
  return normalize(ok.map((e) => ({ n: e.n, startedAt: new Date(e.startedAt).toISOString() })));
}

/** Registra la campaña `n` si este teléfono todavía no la tiene. `added` = la entrada nueva (para avisar una sola vez). */
export function ensureCampaign(list: CampaignLog, n: number, now: Date): { list: CampaignLog; added: CampaignEntry | null } {
  if (list.some((e) => e.n === n)) return { list, added: null };
  const added = { n, startedAt: now.toISOString() };
  return { list: normalize([...list, added]), added };
}

export const campaignOf = (list: CampaignLog, n: number): CampaignEntry | null => list.find((e) => e.n === n) ?? null;

/** Día de campaña: 1 el día que arrancó (días locales, como el resto de la app). */
export const campaignDay = (e: CampaignEntry, now: Date): number => Math.max(1, daysBetween(dayKey(new Date(e.startedAt)), dayKey(now)) + 1);

/** Combinar respaldos: unión por número, la fecha más vieja. */
export const mergeCampaigns = (cur: CampaignLog, inc: CampaignLog): CampaignLog => normalize([...cur, ...inc]);

/** Etiqueta de versión inequívoca entre campañas: «C2 · v0.0.1». */
export const versionTag = (version: string, campaign: number | undefined): string => (campaign ? `C${campaign} · v${version}` : `v${version}`);
