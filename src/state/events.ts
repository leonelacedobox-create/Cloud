import { useEffect } from 'react';
import { STORAGE_KEYS } from '@/config/app';
import { backupDebtWeeks } from '@/core/backup/backup';
import { rankFor } from '@/core/discipline/ranks';
import { lateState, predictArrival } from '@/core/mission/predict';
import { REASON_TEXT } from '@/core/discipline/verdict';
import { diffEvents, parseSnapshot, shouldPop, type EventNotice, type EventSnapshot } from '@/core/notify/events';
import type { InboxEntry } from '@/core/notify/inbox';
import type { NoticeTone } from '@/core/notify/queue';
import { createPersistedStore, useStore } from '@/core/storage/persisted';
import { addDays, dayKey } from '@/core/time/dates';
import { useChallenges } from './challenges';
import { debtOf } from './debt';
import { missionStartDay, useDiscipline } from './ledger';
import { useMission } from './mission';
import { notify, setInboxSink } from './notify';
import { settingsStore } from './settings';
import { storageUsage } from './storage';
import { uiStore } from './ui';
import { useLoadStatus } from './load';

export type InboxItem = InboxEntry;

export interface EventsState {
  snap: EventSnapshot | null;
  inbox: InboxItem[];
}

export const INBOX_MAX = 40;

const TONES: readonly NoticeTone[] = ['ok', 'alert', 'active', 'water'];
const parseInbox = (v: unknown): InboxItem[] =>
  Array.isArray(v)
    ? v.filter((i): i is InboxItem => !!i && typeof i.ts === 'number' && typeof i.title === 'string' && TONES.includes(i.tone)).slice(0, INBOX_MAX)
    : [];

export const eventsStore = createPersistedStore<EventsState>({
  key: STORAGE_KEYS.events,
  version: 1,
  initial: { snap: null, inbox: [] },
  parse: (d) => {
    if (!d || typeof d !== 'object') return null;
    const r = d as { snap?: unknown; inbox?: unknown };
    return { snap: parseSnapshot(r.snap), inbox: parseInbox(r.inbox) };
  },
});

/** Registra la foto nueva y devuelve los avisos que corresponden (persistiéndolos en la bandeja). */
export function applySnapshot(next: EventSnapshot, now = Date.now()): EventNotice[] {
  const { snap, inbox } = eventsStore.get();
  const events = diffEvents(snap, next);
  const items = events.map((e) => ({ ts: now, tone: e.tone, title: e.title, body: e.body, read: false }));
  eventsStore.set({ snap: next, inbox: [...items.reverse(), ...inbox].slice(0, INBOX_MAX) });
  return events;
}

/** Guarda un aviso puntual en la bitácora (sin pasar por la foto de estado). */
export function logInbox(i: Omit<InboxItem, 'read'>) {
  eventsStore.set((s) => ({ ...s, inbox: [{ ...i, read: false }, ...s.inbox].slice(0, INBOX_MAX) }));
}
setInboxSink(logInbox);

export const markInboxRead = () => eventsStore.set((s) => ({ ...s, inbox: s.inbox.map((i) => (i.read ? i : { ...i, read: true })) }));
export const clearInbox = () => eventsStore.set((s) => ({ ...s, inbox: [] }));

/** Espera inicial: deja que el libro de días cierre antes de comparar. */
const SETTLE_MS = 1500;

/** Observa el estado y emite avisos de logros/fallos al cambiar. Montar una sola vez (App). */
export function useEventWatcher() {
  const m = useMission();
  const d = useDiscipline();
  const ch = useChallenges();
  const { lastBackup } = useStore(uiStore);
  const today = dayKey();
  const load = useLoadStatus(today);

  let snap: EventSnapshot | null = null;
  if (m && d && ch) {
    const since = missionStartDay(m.profile);
    const km = d.src.runs.filter((r) => r.date >= since).reduce((a, r) => a + r.distanceM, 0) / 1000;
    const rank = rankFor(m.profile.startWeight - m.currentKg, km);
    const y = d.ledger[addDays(today, -1)] ?? null;
    snap = {
      rankIndex: rank.index,
      rankName: rank.rank.name,
      streak: d.streak.current,
      week: ch.weekStart,
      challengesDone: ch.current.filter((c) => c.done).map((c) => c.title),
      closedDay: y ? y.day : null,
      closedStatus: y ? y.status : null,
      closedReasons: y ? y.reasons.map((r) => REASON_TEXT[r]) : [],
      closedPenaltyKm: y ? y.penaltyKm : 0,
      debtKm: debtOf(d, today).debtKm,
      accomplished: m.accomplished,
      ...(() => {
        const p = predictArrival(m.weights, m.profile.targetWeight, m.profile.deadline, today);
        return { predLate: lateState(p, eventsStore.get().snap?.predLate ?? null), predDate: p.kind === 'eta' && !p.beyond ? p.date : null };
      })(),
      backupWeeks: backupDebtWeeks(lastBackup ? dayKey(new Date(lastBackup)) : null, since, today),
      backupNever: !lastBackup,
      loadLevel: load.level,
      noRest: load.noRest,
    };
  }
  const key = snap ? JSON.stringify(snap) : '';

  useEffect(() => {
    if (!key) return;
    const t = setTimeout(() => {
      const quiet = settingsStore.get().quietWins;
      // El nivel de almacenamiento se mide acá (lee todo localStorage) y no en cada render.
      const next: EventSnapshot = { ...(JSON.parse(key) as EventSnapshot), storageLevel: storageUsage().level };
      for (const e of applySnapshot(next)) if (shouldPop(e, quiet)) notify(e);
    }, SETTLE_MS);
    return () => clearTimeout(t);
  }, [key]);
}
