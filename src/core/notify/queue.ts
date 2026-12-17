export type NoticeTone = 'ok' | 'alert' | 'active' | 'water';

export interface Notice {
  id: string;
  /** Misma clave = reemplaza al aviso anterior (no apila duplicados). */
  key?: string;
  tone: NoticeTone;
  title: string;
  body?: string;
  ts: number;
  /** ms visibles; 0 = hasta que se toque */
  ms: number;
}

const MAX_VISIBLE = 3;
export const DEFAULT_MS: Record<NoticeTone, number> = { ok: 3500, active: 3500, water: 2500, alert: 6000 };

/**
 * Agrega un aviso: reemplaza por clave, el más nuevo arriba, recorta a `max`. Al recortar se van primero los pasajeros
 * más viejos: uno fijo («hasta que se toque», como almacenamiento lleno) no lo tapan tres avisos de rutina.
 */
export function pushNotice(list: readonly Notice[], n: Notice, max = MAX_VISIBLE): Notice[] {
  const all = [n, ...(n.key ? list.filter((x) => x.key !== n.key) : list)];
  while (all.length > max) {
    let i = all.length - 1;
    while (i > 0 && all[i]!.ms === 0) i--;
    all.splice(i > 0 ? i : all.length - 1, 1);
  }
  return all;
}

export const dropNotice = (list: readonly Notice[], id: string): Notice[] => list.filter((n) => n.id !== id);
