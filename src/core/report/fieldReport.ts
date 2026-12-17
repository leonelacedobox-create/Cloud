/**
 * Reporte de campo del día: el parte militar de una jornada (en curso o cerrada). Lógica pura: recibe el veredicto
 * y los registros del día y devuelve estado, titular, líneas con su color y las órdenes que faltan.
 */
import { REASON_TEXT, type DayVerdict } from '@/core/discipline/verdict';
import { SLEEP_MIN_H } from '@/core/discipline/checklist';

export type ReportStatus = 'ok' | 'fail' | 'open' | 'risk' | 'void';
export type ReportTone = 'ok' | 'alert' | 'active' | 'dim';

export interface ReportInput {
  verdict: DayVerdict;
  /** día cerrado (ayer o antes) o todavía en curso */
  closed: boolean;
  /** hora local (0–23): de noche lo que falta pasa a zona roja */
  hour: number;
  /** día N de la misión */
  missionDay: number;
  waterMl: number;
  waterGoalMl: number;
  sleepH: number | null;
  steps: number | null;
  runs: number;
  /** repeticiones equivalentes de fuerza */
  strengthEq: number;
  /** minutos de rutinas / HIIT que cuentan como entreno */
  workoutMin: number;
  /** peso cargado ese día (null = sin pesaje) */
  kgToday: number | null;
  /** último peso anterior a ese día */
  kgPrev: number | null;
  /** peso del cuerpo para pasar exceso a km */
  bodyKg: number;
  streak: number;
}

export interface ReportLine {
  id: 'food' | 'margin' | 'run' | 'strength' | 'steps' | 'water' | 'sleep' | 'weight';
  label: string;
  value: string;
  tone: ReportTone;
}

export interface FieldReport {
  status: ReportStatus;
  /** «DÍA 12 · CERRADO» */
  title: string;
  headline: string;
  lines: ReportLine[];
  /** órdenes pendientes (solo en curso) */
  pending: string[];
  /** objetivos cumplidos: comida cargada, déficit, entreno, agua, sueño */
  score: { done: number; total: number };
  penaltyKm: number;
}

/** Desde esta hora, lo que falta del día ya es urgencia. */
export const RISK_HOUR = 20;

const n0 = (v: number) => Math.round(v).toLocaleString('es-AR');
const n1 = (v: number) => v.toLocaleString('es-AR', { minimumFractionDigits: 1, maximumFractionDigits: 1 });
const n2 = (v: number) => v.toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const hhmm = (h: number) => `${Math.floor(h)}:${String(Math.round((h % 1) * 60)).padStart(2, '0')} h`;
const signed = (v: number) => `${v > 0 ? '+' : v < 0 ? '−' : '±'}${n1(Math.abs(v))}`;

export function fieldReport(i: ReportInput): FieldReport {
  const v = i.verdict;
  const budget = v.limit + v.burned;
  const excess = v.eaten - budget;
  const over = v.logged && excess > 0;
  const waterOk = i.waterMl >= i.waterGoalMl;
  const sleepOk = (i.sleepH ?? 0) >= SLEEP_MIN_H;
  const goals = [v.logged, v.logged && !over, v.trained, waterOk, sleepOk];
  const score = { done: goals.filter(Boolean).length, total: goals.length };

  const lines: ReportLine[] = [];
  if (v.status !== 'void') {
    lines.push({ id: 'food', label: 'Ingesta', value: v.logged ? `${n0(v.eaten)} / ${n0(budget)} kcal` : 'Sin cargar', tone: !v.logged ? (i.closed ? 'alert' : 'dim') : over ? 'alert' : 'ok' });
    if (v.logged) lines.push({ id: 'margin', label: over ? 'Exceso' : 'Margen', value: `${n0(Math.abs(excess))} kcal`, tone: over ? 'alert' : 'ok' });
  }
  lines.push({ id: 'run', label: 'Carrera', value: v.kmRun > 0 ? `${n2(v.kmRun)} km${i.runs > 1 ? ` · ${i.runs} salidas` : ''}` : 'Sin correr', tone: v.kmRun >= 1 ? 'ok' : v.kmRun > 0 ? 'active' : 'dim' });
  lines.push({
    id: 'strength',
    label: 'Fuerza / rutinas',
    value: i.strengthEq > 0 || i.workoutMin > 0 ? [i.strengthEq > 0 ? `${n0(i.strengthEq)} reps` : '', i.workoutMin > 0 ? `${Math.round(i.workoutMin)} min` : ''].filter(Boolean).join(' · ') : '—',
    tone: i.strengthEq > 0 || i.workoutMin > 0 ? 'ok' : 'dim',
  });
  if (i.steps) lines.push({ id: 'steps', label: 'Pasos', value: n0(i.steps), tone: i.steps >= 10_000 ? 'ok' : 'active' });
  lines.push({ id: 'water', label: 'Agua', value: `${n2(i.waterMl / 1000)} / ${n2(i.waterGoalMl / 1000)} L`, tone: waterOk ? 'ok' : i.waterMl > 0 ? 'active' : 'dim' });
  lines.push({ id: 'sleep', label: 'Sueño', value: i.sleepH === null ? 'Sin cargar' : hhmm(i.sleepH), tone: i.sleepH === null ? 'dim' : sleepOk ? 'ok' : 'active' });
  const delta = i.kgToday !== null && i.kgPrev !== null ? i.kgToday - i.kgPrev : null;
  lines.push({
    id: 'weight',
    label: 'Peso',
    value: i.kgToday === null ? 'Sin pesaje' : `${n1(i.kgToday)} kg${delta !== null ? ` (${signed(delta)})` : ''}`,
    tone: i.kgToday === null ? 'dim' : delta === null ? 'active' : delta < -0.05 ? 'ok' : delta > 0.05 ? 'alert' : 'active',
  });

  const pending: string[] = [];
  if (!i.closed && v.status !== 'void') {
    if (!v.logged) pending.push('Cargá todo lo que comiste');
    if (over) pending.push(`Quemá el exceso: ~${n1(Math.ceil((excess / (i.bodyKg * 1.036)) * 10) / 10)} km`);
    if (!v.trained) pending.push('Entrená: 1 km, 100 reps, 10 min de rutina o 10.000 pasos');
    if (!waterOk) pending.push(`Tomá ${n2((i.waterGoalMl - i.waterMl) / 1000)} L más de agua`);
    if (i.sleepH === null) pending.push('Cargá cuántas horas dormiste');
    if (i.kgToday === null) pending.push('Registrá el pesaje');
  }

  const status: ReportStatus =
    v.status === 'void'
      ? 'void'
      : i.closed
        ? v.status === 'ok'
          ? 'ok'
          : 'fail'
        : over || (i.hour >= RISK_HOUR && (!v.logged || !v.trained))
          ? 'risk'
          : v.logged && v.trained
            ? 'ok'
            : 'open';

  const reasons = v.reasons.map((r) => REASON_TEXT[r].toLowerCase());
  const headline =
    status === 'void'
      ? 'Sin biometría: no hay límite contra el cual medirte. Completá el perfil.'
      : status === 'fail'
        ? `Día perdido: ${reasons.join(' y ')}. Deuda: +${n1(v.penaltyKm)} km.`
        : status === 'ok'
          ? i.closed
            ? 'Día cumplido. Así se hace.'
            : 'Objetivos del día cumplidos. No regales lo ganado.'
          : status === 'risk'
            ? over
              ? `Zona roja: ${n0(excess)} kcal de exceso. Corregilo antes de medianoche.`
              : `Zona roja: ${reasons.join(' y ')}. Quedan horas, no excusas.`
            : `Misión en curso: ${pending.length} ${pending.length === 1 ? 'orden pendiente' : 'órdenes pendientes'}.`;

  return {
    status,
    title: `Día ${i.missionDay} · ${i.closed ? 'cerrado' : 'en curso'}`,
    headline,
    lines,
    pending,
    score,
    penaltyKm: v.penaltyKm,
  };
}

/** Texto plano del reporte (para copiar o compartir como mensaje). */
export function reportText(r: FieldReport, date: string, streak: number): string {
  const out = [`DEFICIT//OS · REPORTE DE CAMPO`, `${r.title.toUpperCase()} · ${date}`, r.headline, ''];
  for (const l of r.lines) out.push(`${l.label}: ${l.value}`);
  out.push('', `Objetivos: ${r.score.done}/${r.score.total} · Racha: ${streak} d`);
  if (r.pending.length) out.push('', 'Pendiente:', ...r.pending.map((p) => `- ${p}`));
  return out.join('\n');
}
