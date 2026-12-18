import type { ReactNode } from 'react';
import { KV } from '@/components/ui/KV';
import { dec, int } from '@/core/format/number';
import { fmtDuration, fmtPace } from '@/core/run/format';
import { BLOCKING } from '@/core/run/routeCheck';
import { useStore } from '@/core/storage/persisted';
import { useReadable } from '@/core/store/store';
import { dayKey } from '@/core/time/dates';
import { routeIssuesStore } from '@/state/run';
import { runsStore } from '@/state/runs';
import { ChaseBar } from './ChaseBar';
import { CHECKPOINT_BONUS_M, CHECKPOINTS, LOAD_FACTOR, type EvacConfig } from './config';
import { isOver, type EvacLive } from './engine';
import { PostMortem } from './PostMortem';
import { modsOf, resultOf, tally, visibleResults, type EvacMod, type EvacOutcome, type EvacResult } from './results';
import { useEvacLive } from './session';
import { evacStore } from './storageAdapter';

/**
 * Cierre del Protocolo de Evacuación (C2 0.0.104): extracción completada, BAJA EN COMBATE o abortada, con lo corrido
 * de verdad, el tiempo en fuga, tu ritmo contra el de la horda y la deuda (si la tenías activada). Va arriba del
 * informe de la carrera (que sigue igual), en el detalle de la carrera del historial y al terminar un simulacro.
 * C2 0.0.105: los extras con que se jugó, puntos de control, frenesíes, lo más cerca que llegó la horda y el gráfico
 * post-mortem (en el historial, solo de las 20 evacuaciones más nuevas).
 */

const MOD_LABEL: Record<EvacMod, string> = {
  surge: 'Oleadas',
  radar: 'Sin radar',
  load: 'Carga pesada',
  hot: 'Extracción caliente',
  cp: 'Puntos de control',
};
const modsLabel = (m: readonly EvacMod[]) => m.map((x) => MOD_LABEL[x]).join(' · ');
/** Extras activados, en una línea («Oleadas · Carga pesada»); vacío si ninguno. */
export const modsText = (c: EvacConfig) => modsLabel(modsOf(c));

const TITLE: Record<EvacOutcome, string> = { EXTRACTED: 'Extracción completada', CAUGHT: 'Baja en combate', ABORTED: 'Evacuación abortada' };
const TONE: Record<EvacOutcome, string> = { EXTRACTED: 'text-ok', CAUGHT: 'text-alert', ABORTED: 'text-dim' };
const EDGE: Record<EvacOutcome, string> = { EXTRACTED: 'border-l-ok', CAUGHT: 'border-l-alert', ABORTED: 'border-l-line' };

const leftKm = (r: EvacResult) => Math.max(0, r.goalKm - r.km);

function verdict(r: EvacResult): string {
  if (r.outcome === 'EXTRACTED') return `Llegaste al helicóptero con la horda a ${int(r.gapM)} m.`;
  if (r.outcome === 'CAUGHT') return `La horda te alcanzó a ${dec(leftKm(r), 2)} km del helicóptero.`;
  return `Cortaste a ${dec(leftKm(r), 2)} km del helicóptero.`;
}

/** Ritmo (s/km) de lo corrido en fuga; null si no hubo distancia. */
const paceOf = (r: EvacResult) => (r.km >= 0.01 && r.fleeMs > 0 ? r.fleeMs / 1000 / r.km : null);

function ClosingCard({ r, l, drill = false, children }: { r: EvacResult; l?: EvacLive; drill?: boolean; children?: ReactNode }) {
  const pace = paceOf(r);
  const horde = 3600 / r.hordeKmh;
  const load = r.mods.includes('load');
  // lo que hacía falta para no perder terreno: el ritmo de la horda, o más rápido con carga pesada
  const need = load ? horde * LOAD_FACTOR : horde;
  return (
    <section
      className={`border border-l-4 border-line bg-panel p-3 ${EDGE[r.outcome]}`}
      aria-labelledby={`evac-close-${r.at}`}
      data-evac-close={r.outcome}
    >
      <p className="text-[0.5625rem] font-bold uppercase tracking-[0.25em] text-dim">Protocolo de evacuación · cierre</p>
      <h2 id={`evac-close-${r.at}`} className={`mt-1 text-[clamp(1.5rem,8vw,2.25rem)] font-black uppercase leading-none tracking-[0.04em] ${TONE[r.outcome]}`}>
        {TITLE[r.outcome]}
      </h2>
      <p className="mt-1.5 text-xs font-semibold uppercase leading-snug tracking-[0.1em] text-ink" data-evac-verdict>
        {verdict(r)}
      </p>
      {l && <ChaseBar l={l} />}
      <dl className="mt-2">
        <KV k={drill ? 'Recorrido simulado' : 'Recorrido real'} v={`${dec(r.km, 2)} de ${dec(r.goalKm)} km`} tone={r.outcome === 'EXTRACTED' ? 'text-ok' : 'text-ink'} />
        <KV k="En fuga" v={fmtDuration(r.fleeMs)} />
        <KV k="Tu ritmo" v={pace === null ? '—' : `${fmtPace(pace)} /km`} tone={pace !== null && pace <= need ? 'text-ok' : 'text-alert'} />
        <KV k="Horda" v={`${fmtPace(horde)} /km · ${dec(r.hordeKmh)} km/h`} tone="text-active" />
        {load && <KV k="Con carga, el mínimo" v={`${fmtPace(need)} /km`} tone="text-active" />}
        {r.minGapM !== null && <KV k="La horda llegó a" v={`${int(r.minGapM)} m`} tone={r.minGapM < 50 ? 'text-alert' : 'text-ink'} />}
        {r.mods.includes('cp') && <KV k="Puntos de control" v={`${r.cps} de ${CHECKPOINTS.length} · +${int(r.cps * CHECKPOINT_BONUS_M)} m`} tone={r.cps === CHECKPOINTS.length ? 'text-ok' : 'text-ink'} />}
        {(r.mods.includes('surge') || r.frenzies > 0) && <KV k="Frenesíes" v={String(r.frenzies)} />}
        {r.mods.length > 0 && <KV k="Extras" v={modsLabel(r.mods)} tone="text-active" />}
      </dl>
      <PostMortem trace={r.trace} needKmh={3600 / need} outcome={r.outcome} />
      {r.outcome === 'CAUGHT' &&
        !drill &&
        (r.debtKm > 0 ? (
          <p className="mt-2 border-l-4 border-alert bg-void p-2 text-xs font-bold uppercase tracking-[0.1em] text-alert" data-evac-debt={r.debtKm}>
            +{dec(r.debtKm)} km de deuda: lo que faltaba hasta el helicóptero. Se paga con los km de los próximos días.
          </p>
        ) : (
          <p className="mt-2 text-[0.625rem] font-semibold uppercase tracking-[0.1em] text-dim">Sin deuda: «Deuda si te atrapan» está apagada.</p>
        ))}
      {children}
    </section>
  );
}

const Note = ({ tone, children }: { tone: string; children: ReactNode }) => (
  <p className={`mt-2 text-[0.625rem] font-bold uppercase tracking-[0.12em] ${tone}`} data-evac-note>
    {children}
  </p>
);

/** Arriba del informe de la carrera, al terminar una evacuación con GPS. */
export function EvacuationSummary() {
  const l = useEvacLive();
  const log = useStore(evacStore).log;
  const issues = useReadable(routeIssuesStore);
  if (!l || l.sim || !isOver(l)) return null;
  const r = log.find((x) => x.at === l.endedAt) ?? resultOf(l, dayKey(new Date(l.endedAt ?? l.lastT)));
  const pending = !r.runId && issues.some((i) => BLOCKING.includes(i));
  return (
    <ClosingCard r={r} l={l}>
      {r.runId ? (
        <Note tone="text-ok">✔ La carrera ya está en el historial con sus km y kcal reales.</Note>
      ) : pending ? (
        <Note tone="text-active">La ruta espera tu decisión (abajo). Si la descartás, el resultado tampoco cuenta.</Note>
      ) : (
        <Note tone="text-dim">Muy corta para el historial; el resultado queda anotado igual.</Note>
      )}
    </ClosingCard>
  );
}

/** Al terminar un simulacro: el mismo cierre, sin historial ni deuda. */
export function DrillSummary({ l }: { l: EvacLive }) {
  const r = resultOf(l, dayKey(new Date(l.endedAt ?? l.lastT)));
  return (
    <ClosingCard r={r} l={l} drill>
      <Note tone="text-dim">Simulacro: nada va al historial ni a la deuda.</Note>
    </ClosingCard>
  );
}

/** En el detalle de una carrera del historial que fue una evacuación. */
export function EvacuationRunNote({ runId }: { runId: string }) {
  const r = useStore(evacStore).log.find((x) => x.runId === runId);
  if (!r) return null;
  return (
    <ClosingCard r={r}>
      {!r.trace.length && r.minGapM !== null && <Note tone="text-dim">El gráfico se guarda solo en las 20 evacuaciones más nuevas.</Note>}
    </ClosingCard>
  );
}

const TAG: Record<EvacOutcome, { text: string; tone: string }> = {
  EXTRACTED: { text: 'Evac ✓', tone: 'text-ok' },
  CAUGHT: { text: 'Evac ✕', tone: 'text-alert' },
  ABORTED: { text: 'Evac –', tone: 'text-dim' },
};

/** Para la lista del historial: qué carreras fueron evacuaciones y cómo terminaron. */
export function useEvacTags(): ReadonlyMap<string, { text: string; tone: string }> {
  const log = useStore(evacStore).log;
  return new Map(log.filter((r) => r.runId).map((r) => [r.runId!, TAG[r.outcome]] as const));
}

/** Sumatoria en la tarjeta de Correr: cuántas, cómo terminaron, km reales en fuga y deuda que dejaron. */
export function EvacuationTally() {
  const log = useStore(evacStore).log;
  const runs = useStore(runsStore);
  const t = tally(visibleResults(log, new Set(runs.map((r) => r.id))));
  if (!t.total) return null;
  const parts = [
    `${t.extracted} ${t.extracted === 1 ? 'extracción' : 'extracciones'}`,
    `${t.caught} ${t.caught === 1 ? 'baja' : 'bajas'}`,
    t.aborted ? `${t.aborted} ${t.aborted === 1 ? 'abortada' : 'abortadas'}` : '',
    `${dec(t.km, 1)} km en fuga`,
    t.debtKm ? `${dec(t.debtKm)} km de deuda` : '',
  ].filter(Boolean);
  return (
    <p className="mt-1 text-[0.625rem] font-bold uppercase tracking-[0.12em] text-dim" data-evac-tally>
      Registro: {parts.join(' · ')}
    </p>
  );
}
