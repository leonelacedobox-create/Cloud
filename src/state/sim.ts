import { STORAGE_KEYS } from '@/config/app';
import { checkSum, type Backup } from '@/core/backup/backup';
import { planImport } from '@/core/backup/restore';
import { updateAllowed } from '@/core/pwa/update';
import type { AuditIssue } from '@/core/audit/audit';
import { simIssues } from '@/core/sim/clean';
import { generateSim, SIM_ID } from '@/core/sim/generate';
import { getLocalStorage } from '@/core/storage/localStore';
import { vaultAvailable, vaultDel, vaultGet, vaultPut } from '@/core/storage/vault';
import { dayKey } from '@/core/time/dates';
import { auditInput, repairData, type RepairOutcome } from './audit';
import { autoCopies, importTargets, reloadPage, replaceAndReload, snapshotNow, STORES, type ApplyOutcome, type AutoCopy, type Snapshot } from './backup';
import { runStore } from './run';
import { readSimFlag, simActive } from './simFlag';

/** Copia de los datos reales mientras dura la simulación. */
export const SIM_REAL = 'sim:real';

/** Siguen siendo del operador durante la simulación: cómo se ve y suena la app, sus frases y atajos. */
const KEEP = ['settings', 'ui', 'phrases', 'campaign', 'foods'] as const;

const env = (name: string, data: unknown) => ({ v: STORES[name]!.version, data });

/** El «respaldo» que se carga al simular: campaña generada + lo que se conserva del operador. */
export function simBackup(today: string, now: number, seed: number): Backup {
  const g = generateSim(today, now, seed);
  const keys: Record<string, unknown> = {
    profile: env('profile', g.profile),
    weights: env('weights', g.weights),
    runs: env('runs', g.runs),
    days: env('days', g.days),
    strength: env('strength', g.strength),
    workouts: env('workouts', g.workouts),
    measures: env('measures', g.measures),
    caffeine: env('caffeine', g.caffeine),
    pains: env('pains', g.pains),
    cravings: env('cravings', g.cravings),
  };
  for (const name of KEEP) keys[name] = env(name, STORES[name]!.get());
  // se entra por el HUD
  const ui = keys.ui as { data: Record<string, unknown> };
  keys.ui = { ...ui, data: { ...ui.data, tab: 'hud' } };
  return { format: 'deficit-os-backup', schema: 1, app: 'sim', version: '', exportedAt: new Date(now).toISOString(), keys };
}

const fail = (error: string) => ({ ok: false, error }) as const;

/**
 * Entra en simulación: guarda los datos reales en la bóveda (y comprueba que se pueden releer enteros), carga la
 * campaña de prueba y recarga. Si algo falla antes de escribir, no se toca nada.
 */
export async function enterSim(o: { seed?: number; reload?: () => void; now?: Date } = {}): Promise<ApplyOutcome> {
  if (simActive()) return fail('Ya estás en modo simulación.');
  if (!updateAllowed(runStore.get().status)) return fail('Terminá la carrera antes de simular.');
  const storage = getLocalStorage();
  if (!storage) return fail('Almacenamiento no disponible.');
  if (!(await vaultAvailable())) return fail('Sin bóveda local en este navegador: no hay dónde guardar tus datos reales mientras simulás.');
  const real = snapshotNow(storage);
  if (!(await vaultPut(SIM_REAL, real))) return fail('No se pudo guardar una copia de tus datos reales. No se tocó nada.');
  const back = await vaultGet<Snapshot>(SIM_REAL);
  if (!back?.backup || checkSum(back.backup) !== 'ok') return fail('La copia de tus datos reales no se pudo verificar. No se tocó nada.');
  const now = o.now ?? new Date();
  const seed = o.seed ?? (now.getTime() % 9973) + 1;
  const b = simBackup(dayKey(now), now.getTime(), seed);
  const plan = planImport(b, importTargets());
  if (!plan.ok) return fail(plan.blockers[0] ?? 'Datos de prueba inválidos.');
  // la marca va antes que los datos: si la app se corta en el medio, nunca quedan datos de prueba sin marca
  // (la limpieza del arranque borraría la copia real creyendo que ya volvió)
  try {
    storage.setItem(STORAGE_KEYS.sim, JSON.stringify({ since: now.toISOString(), seed }));
  } catch {
    return fail('Sin espacio para marcar la simulación. No se tocó nada.');
  }
  const r = replaceAndReload(b, plan, { kind: 'sim-on', counts: plan.counts }, o.reload ?? reloadPage);
  if (!r.ok) storage.removeItem(STORAGE_KEYS.sim);
  return r;
}

/** Sale de la simulación: vuelven exactos los datos reales; lo cargado mientras tanto se descarta. */
export async function exitSim(o: { reload?: () => void } = {}): Promise<ApplyOutcome> {
  if (!simActive()) return fail('No estás en modo simulación.');
  if (!updateAllowed(runStore.get().status)) return fail('Terminá la carrera antes de salir de la simulación.');
  const s = await vaultGet<Snapshot>(SIM_REAL);
  if (!s?.backup) return fail('No se encontró la copia de tus datos reales en el teléfono.');
  const plan = planImport(s.backup, importTargets(), { requireProfile: false });
  if (!plan.ok) return fail(plan.blockers[0] ?? 'La copia de tus datos reales está dañada.');
  return replaceAndReload(s.backup, plan, { kind: 'sim-off', counts: plan.counts }, o.reload ?? reloadPage, (st) => st.removeItem(STORAGE_KEYS.sim));
}

/** Registros generados por la simulación que hay ahora en los datos (fuera de simulación: mezclados). */
export const simLeftovers = (): AuditIssue[] => simIssues(auditInput());
/** ¿Quedan registros generados por la simulación en lo que hay ahora? */
export const hasSimData = () => simLeftovers().length > 0;

/** Quita los datos de prueba mezclados con los reales (con punto para deshacer) y la copia que ya no hace falta. */
export async function cleanSimData(): Promise<RepairOutcome> {
  if (simActive()) return { ok: false, error: 'Estás en simulación: para volver a tus datos, salí.' };
  const r = await repairData(simLeftovers());
  if (r.ok) await tidySim();
  return r;
}

/** La última copia automática con datos reales (las de la simulación no existen: se pausan). */
export async function rescueCopy(): Promise<AutoCopy | null> {
  const list = await autoCopies();
  const real = (c: AutoCopy) => c.inspection.ok && c.inspection.plan.ok && !c.inspection.backup.sim && !JSON.stringify(c.inspection.backup.keys).includes(`"${SIM_ID}`);
  return list.find((c) => c.kind === 'auto' && !c.damaged && real(c)) ?? null;
}

/** Salida de emergencia si la copia real se perdió: volver a una copia automática real. */
export async function exitSimFromCopy(copy: AutoCopy, o: { reload?: () => void } = {}): Promise<ApplyOutcome> {
  if (!simActive()) return fail('No estás en modo simulación.');
  if (!copy.inspection.ok) return fail('La copia no se puede leer.');
  const { backup, plan } = copy.inspection;
  return replaceAndReload(backup, plan, { kind: 'sim-off', counts: plan.counts }, o.reload ?? reloadPage, (st) => st.removeItem(STORAGE_KEYS.sim));
}

/** Última salida: descartar la simulación y empezar de cero (quedan ajustes, frases, atajos y campaña). */
export function discardSim(o: { reload?: () => void } = {}): ApplyOutcome {
  if (!simActive()) return fail('No estás en modo simulación.');
  const keys: Record<string, unknown> = {};
  for (const name of KEEP) keys[name] = env(name, STORES[name]!.get());
  const b: Backup = { format: 'deficit-os-backup', schema: 1, app: 'sim', version: '', exportedAt: new Date().toISOString(), keys };
  const plan = planImport(b, importTargets(), { requireProfile: false });
  if (!plan.ok) return fail(plan.blockers[0] ?? 'No se pudo.');
  return replaceAndReload(b, plan, { kind: 'sim-off', counts: plan.counts }, o.reload ?? reloadPage, (st) => st.removeItem(STORAGE_KEYS.sim));
}

/** ¿Está la copia de los datos reales? (si no, la salida normal no anda). */
export const hasRealCopy = async () => (await vaultGet(SIM_REAL)) !== null;

/**
 * Al arrancar fuera de simulación, la copia de la última ya no hace falta (los datos reales volvieron).
 * Si todavía hay registros de prueba a la vista, la copia se queda: es la única forma de volver.
 */
export async function tidySim(): Promise<void> {
  if (simActive() || hasSimData()) return;
  if ((await vaultGet(SIM_REAL)) !== null) await vaultDel(SIM_REAL);
}

export { readSimFlag, simActive };
