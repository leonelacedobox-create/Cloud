import { uid } from '@/core/id';
import { DEFAULT_MS, dropNotice, pushNotice, type Notice, type NoticeTone } from '@/core/notify/queue';
import { createStore } from '@/core/store/store';
import { feedback, toneSfx } from './feedback';

/** Avisos visibles (en memoria). */
export const noticesStore = createStore<Notice[]>([]);

const timers = new Map<string, ReturnType<typeof setTimeout>>();

export function dismiss(id: string) {
  const t = timers.get(id);
  if (t) clearTimeout(t);
  timers.delete(id);
  noticesStore.set((l) => dropNotice(l, id));
}

export interface NotifyInput {
  tone: NoticeTone;
  title: string;
  body?: string;
  key?: string;
  ms?: number;
  /** sin sonido/vibración (el llamador ya da su propia señal) */
  quiet?: boolean;
  /** además se guarda en la bitácora de eventos */
  log?: boolean;
}

type InboxSink = (i: { ts: number; tone: NoticeTone; title: string; body?: string }) => void;
let sink: InboxSink | null = null;
/** La bitácora se registra sola (evita dependencia circular con events). */
export const setInboxSink = (s: InboxSink) => void (sink = s);

/** Filtro de avisos: si devuelve true, el aviso no salta (va solo a la bitácora si corresponde). */
type Gate = (i: NotifyInput) => boolean;
let gate: Gate | null = null;
export const setNotifyGate = (g: Gate | null) => void (gate = g);

/** Muestra un aviso visual. Devuelve su id. */
export function notify(i: NotifyInput): string {
  const n: Notice = { id: uid(), key: i.key, tone: i.tone, title: i.title, body: i.body, ts: Date.now(), ms: i.ms ?? DEFAULT_MS[i.tone] };
  if (gate?.(i)) {
    if (i.log) sink?.({ ts: n.ts, tone: n.tone, title: n.title, body: n.body });
    return n.id;
  }
  const replaced = i.key ? noticesStore.get().find((x) => x.key === i.key) : undefined;
  if (replaced) dismiss(replaced.id);
  noticesStore.set((l) => pushNotice(l, n));
  // los que quedaron fuera de la pila pierden su temporizador
  const alive = new Set(noticesStore.get().map((x) => x.id));
  for (const [id, t] of timers) if (!alive.has(id)) (clearTimeout(t), timers.delete(id));
  if (n.ms > 0) timers.set(n.id, setTimeout(() => dismiss(n.id), n.ms));
  if (!i.quiet) feedback(toneSfx[i.tone]);
  if (i.log) sink?.({ ts: n.ts, tone: n.tone, title: n.title, body: n.body });
  return n.id;
}
