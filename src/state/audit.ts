import { auditData, fixable, repair, type AuditInput, type AuditIssue } from '@/core/audit/audit';
import { flushAllStores } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import { saveUndoPoint } from './backup';
import { daysStore } from './days';
import { logInbox } from './events';
import { ledgerStore } from './ledger';
import { measuresStore } from './measures';
import { profileStore } from './profile';
import { runsStore } from './runs';
import { strengthStore } from './strength';
import { uiStore } from './ui';
import { weightsStore } from './weights';
import { workoutsStore } from './workouts';
import { caffeineStore } from './caffeine';
import { painsStore } from './pains';
import { galleryStore } from './gallery';
import { simActive } from './simFlag';

/** Lo guardado ahora, en la forma que revisa la auditoría. */
export const auditInput = (): AuditInput => ({
  profile: profileStore.get(),
  weights: weightsStore.get(),
  runs: runsStore.get(),
  days: daysStore.get(),
  measures: measuresStore.get(),
  strength: strengthStore.get(),
  workouts: workoutsStore.get(),
  caffeine: caffeineStore.get(),
  pains: painsStore.get(),
  gallery: galleryStore.get(),
  ledger: ledgerStore.get(),
});

/** Corre la auditoría sobre lo guardado ahora. */
export const runAudit = (now = new Date()): AuditIssue[] => auditData(auditInput(), dayKey(now), now.getTime(), { sim: simActive() });

export type RepairOutcome = { ok: true; fixed: number } | { ok: false; error: string };

/** Repara lo reparable. Antes guarda un punto para deshacer: si no se puede, no toca nada. */
export async function repairData(issues: readonly AuditIssue[]): Promise<RepairOutcome> {
  const todo = fixable(issues);
  if (!todo.length) return { ok: true, fixed: 0 };
  if (!(await saveUndoPoint())) return { ok: false, error: 'No se pudo guardar una copia para deshacer. Exportá un respaldo primero.' };
  const r = repair(auditInput(), todo);
  if (r.weights) weightsStore.set([...r.weights]);
  if (r.runs) runsStore.set([...(r.runs as ReturnType<typeof runsStore.get>)]);
  if (r.days) daysStore.set(r.days as ReturnType<typeof daysStore.get>);
  if (r.measures) measuresStore.set([...(r.measures as ReturnType<typeof measuresStore.get>)]);
  if (r.strength) strengthStore.set([...(r.strength as ReturnType<typeof strengthStore.get>)]);
  if (r.workouts) workoutsStore.set([...(r.workouts as ReturnType<typeof workoutsStore.get>)]);
  if (r.caffeine) caffeineStore.set([...(r.caffeine as ReturnType<typeof caffeineStore.get>)]);
  if (r.pains) painsStore.set([...(r.pains as ReturnType<typeof painsStore.get>)]);
  if (r.gallery) galleryStore.set([...(r.gallery as ReturnType<typeof galleryStore.get>)]);
  if (r.ledger) ledgerStore.set(r.ledger as ReturnType<typeof ledgerStore.get>);
  flushAllStores();
  return { ok: true, fixed: todo.length };
}

/** Auditoría silenciosa al abrir: si encuentra algo, lo deja en la bitácora (una vez por día). */
export function bootAudit(now = new Date()) {
  if (!profileStore.get()) return;
  const today = dayKey(now);
  if (uiStore.get().auditNotified === today) return;
  const xs = runAudit(now);
  if (!xs.length) return;
  uiStore.set((s) => ({ ...s, auditNotified: today }));
  const sim = xs.filter((x) => x.kind === 'sim').length;
  logInbox({
    ts: now.getTime(),
    tone: 'alert',
    title: `Auditoría: ${xs.length} dato${xs.length === 1 ? '' : 's'} inválido${xs.length === 1 ? '' : 's'}`,
    body: sim
      ? `${sim} son datos de prueba de la simulación mezclados con los tuyos. Limpialos en Ajustes → Modo simulación o Auditoría de datos.`
      : 'Fechas futuras o valores imposibles. Revisalos en Ajustes → Auditoría de datos.',
  });
}
