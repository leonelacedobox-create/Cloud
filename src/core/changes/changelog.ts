import { compareApp, type AppRef } from '@/core/backup/restore';

/** Una fila del registro: versión, marca opcional («Android») y qué cambió. */
export interface Change {
  campaign: number;
  version: string;
  /** lo que sigue a la versión en la celda: «0.0.99 · Android» → «Android» */
  tag: string | null;
  text: string;
}

export interface CampaignLog {
  campaign: number;
  /** «0.0.1 → 1.0.0» */
  span: string;
  changes: Change[];
}

const SECTION = /^##\s+Campaña\s+(\d+)\s*(?:\(([^)]*)\))?/;
const ROW = /^\|\s*(\d+(?:\.\d+)+)\s*(?:·\s*([^|]*?))?\s*\|\s*(.*?)\s*\|\s*$/;

/** Saca el markdown que no se lee bien en pantalla (código, negritas, links) dejando el texto. */
export const plain = (s: string) =>
  s
    .replace(/`([^`]*)`/g, '$1')
    .replace(/\*\*([^*]*)\*\*/g, '$1')
    .replace(/\[([^\]]*)\]\([^)]*\)/g, '$1')
    .replace(/\\\|/g, '|');

/** Lee CHANGELOG.md: secciones «## Campaña N (…)» con su tabla «| versión | cambios |», de la más nueva a la más vieja. */
export function parseChangelog(md: string): CampaignLog[] {
  const out: CampaignLog[] = [];
  let cur: CampaignLog | null = null;
  for (const line of md.split(/\r?\n/)) {
    const s = SECTION.exec(line);
    if (s) {
      cur = { campaign: Number(s[1]), span: (s[2] ?? '').trim(), changes: [] };
      out.push(cur);
      continue;
    }
    if (!cur) continue;
    const r = ROW.exec(line);
    if (!r) continue;
    cur.changes.push({ campaign: cur.campaign, version: r[1]!, tag: r[2]?.trim() || null, text: plain(r[3]!) });
  }
  return out.sort((a, b) => b.campaign - a.campaign);
}

const ref = (c: Change): AppRef => ({ version: c.version, campaign: c.campaign });

/** Cambios después de `from` (excluido) hasta `to` (incluido), del más nuevo al más viejo. */
export function changesBetween(logs: readonly CampaignLog[], from: AppRef, to: AppRef): Change[] {
  return logs
    .flatMap((l) => l.changes)
    .filter((c) => compareApp(ref(c), from) > 0 && compareApp(ref(c), to) <= 0)
    .sort((a, b) => compareApp(ref(b), ref(a)));
}

/** Busca en versión, marca y texto (sin tildes ni mayúsculas). */
const fold = (s: string) => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
export function searchChanges(list: readonly Change[], q: string): Change[] {
  const words = fold(q).split(/\s+/).filter(Boolean);
  if (!words.length) return [...list];
  return list.filter((c) => {
    const hay = fold(`${c.version} ${c.tag ?? ''} ${c.text}`);
    return words.every((w) => hay.includes(w));
  });
}

/** Qué hacer al arrancar con lo último que vio el usuario. */
export type Novelty =
  /** primera vez (alta nueva) o misma versión: solo anotar */
  | { kind: 'mark' }
  /** actualización dentro de la campaña: anunciar */
  | { kind: 'update'; from: AppRef }
  /** cambio de campaña o vuelta atrás: anotar sin anunciar (la campaña nueva tiene su propio aviso) */
  | { kind: 'skip' };

/**
 * `seen` es lo último anotado; si nunca se anotó (versiones anteriores a C2 v0.0.84) vale la versión del arranque
 * anterior, asumida de la campaña actual. Sin misión no hay a quién anunciarle nada.
 */
export function novelty(seen: AppRef | null, prevBoot: string | null, current: AppRef, hasMission: boolean): Novelty {
  const base = seen ?? (prevBoot ? { version: prevBoot, campaign: current.campaign } : null);
  if (!base || !hasMission) return { kind: 'mark' };
  const d = compareApp(base, current);
  if (d === 0) return { kind: 'mark' };
  if (d > 0 || base.campaign !== current.campaign) return { kind: 'skip' };
  return { kind: 'update', from: base };
}
