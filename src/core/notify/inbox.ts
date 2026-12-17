import { addDays, dayKey, fmtDay, type DayKey } from '@/core/time/dates';
import type { NoticeTone } from './queue';

export interface InboxEntry {
  ts: number;
  tone: NoticeTone;
  title: string;
  body?: string;
  read: boolean;
}

export interface InboxGroup<T extends InboxEntry = InboxEntry> {
  day: DayKey;
  label: string;
  items: T[];
}

/** Agrupa la bandeja por día (más nuevo primero): Hoy / Ayer / fecha. */
export function groupInbox<T extends InboxEntry>(items: readonly T[], today: DayKey): InboxGroup<T>[] {
  const yesterday = addDays(today, -1);
  const out: InboxGroup<T>[] = [];
  for (const it of [...items].sort((a, b) => b.ts - a.ts)) {
    const day = dayKey(new Date(it.ts));
    let g = out[out.length - 1];
    if (!g || g.day !== day) {
      g = { day, label: day === today ? 'Hoy' : day === yesterday ? 'Ayer' : fmtDay(day), items: [] };
      out.push(g);
    }
    g.items.push(it);
  }
  return out;
}

/** Sin leer: cantidad y si alguno es alerta (la campana se pinta de rojo). */
export function unreadOf(items: readonly InboxEntry[]): { count: number; alert: boolean } {
  let count = 0;
  let alert = false;
  for (const i of items)
    if (!i.read) {
      count++;
      if (i.tone === 'alert') alert = true;
    }
  return { count, alert };
}

/** Texto del contador: más de 9 → «9+». */
export const badgeText = (n: number): string => (n > 9 ? '9+' : String(n));
