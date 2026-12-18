import { Screen } from '@/components/layout/Screen';
import { Button } from '@/components/ui/Button';
import { Slider } from '@/components/ui/Slider';
import { dec, int } from '@/core/format/number';
import { fmtDuration, fmtPace } from '@/core/run/format';
import { useReadable } from '@/core/store/store';
import { runStore } from '@/state/run';
import { catchInS, edgeMps, isLive, isOver, leftM, maxGapM, progressM, stalled, type EvacLive, type EvacPhase } from './engine';
import { closeEvac, endDrill, setDrillKmh, useDrillKmh, useEvacLive } from './session';

/**
 * HUD de persecución (C2 0.0.102): barra Horda → Operador → Helicóptero, brecha y extracción en grande, tendencia
 * («te alcanzan en…»), pulso rojo bajo 50 m. Va arriba de los números de la carrera; el bloqueo anti-toque es el de
 * siempre (se activa solo en el «ya»). Con «reducir movimiento» el pulso queda en rojo fijo.
 */

const PHASE: Record<EvacPhase, string> = {
  IDLE: 'Sin evacuación',
  COUNTDOWN: 'Cuenta regresiva',
  ACTIVE: 'En fuga',
  CRITICAL: 'Crítico · la horda encima',
  EXTRACTED: 'Extracción completada',
  CAUGHT: 'Baja en combate',
  ABORTED: 'Evacuación abortada',
};
const BORDER: Record<EvacPhase, string> = {
  IDLE: 'border-l-line',
  COUNTDOWN: 'border-l-active',
  ACTIVE: 'border-l-active',
  CRITICAL: 'border-l-alert',
  EXTRACTED: 'border-l-ok',
  CAUGHT: 'border-l-alert',
  ABORTED: 'border-l-line',
};
const TEXT: Record<EvacPhase, string> = {
  IDLE: 'text-dim',
  COUNTDOWN: 'text-active',
  ACTIVE: 'text-active',
  CRITICAL: 'text-alert',
  EXTRACTED: 'text-ok',
  CAUGHT: 'text-alert',
  ABORTED: 'text-dim',
};

const BIG = 'text-[clamp(2rem,7dvh,3.25rem)] short:text-3xl low:text-2xl';

function Metric({ label, value, unit, tone, data }: { label: string; value: string; unit: string; tone: string; data: string }) {
  return (
    <div className="min-w-0 low:flex low:items-baseline low:gap-2" {...{ [data]: '' }}>
      <p className="text-[0.5625rem] font-semibold uppercase tracking-[0.2em] text-dim">{label}</p>
      <p className={`font-black leading-none tabular-nums ${BIG} ${tone}`}>
        {value}
        <span className="ml-1 text-xs font-bold text-dim">{unit}</span>
      </p>
    </div>
  );
}

/** Horda (rojo) a la izquierda, helicóptero (ámbar) a la derecha y el operador (verde) entre los dos, a escala. */
function ChaseBar({ l }: { l: EvacLive }) {
  const gap = Math.max(0, l.gapM);
  const total = gap + leftM(l);
  const op = total > 0 ? gap / total : 1;
  const at = `${(op * 100).toFixed(2)}%`;
  return (
    <div className="mt-2 short:mt-1" aria-hidden data-evac-bar={op.toFixed(3)}>
      <div className="relative h-5 low:h-3">
        <div className="absolute inset-x-0 top-1/2 border-t-2 border-dashed border-active/50" />
        <div className="absolute left-0 top-1/2 h-2 -translate-y-1/2 bg-alert/60" style={{ width: at }} />
        <span className="absolute inset-y-0 left-0 w-1.5 bg-alert" />
        <span className="absolute inset-y-0 w-2 -translate-x-1/2 border border-void bg-ok" style={{ left: at }} />
        <span className="absolute inset-y-0 right-0 w-1.5 bg-active" />
      </div>
      <div className="relative mt-0.5 flex justify-between text-[0.5625rem] font-bold uppercase tracking-[0.2em] short:hidden">
        <span className="text-alert">Horda</span>
        {/* debajo del operador, sin pisar los rótulos de las puntas */}
        <span className="absolute -translate-x-1/2 text-ok" style={{ left: `${(Math.min(0.6, Math.max(0.26, op)) * 100).toFixed(2)}%` }}>
          Vos
        </span>
        <span className="text-active">Helicóptero</span>
      </div>
    </div>
  );
}

/** Cómo viene la persecución: lo que hay que hacer, en una línea. */
function Trend({ l, paused }: { l: EvacLive; paused: boolean }) {
  let text: string;
  let tone = 'text-alert';
  const catchIn = catchInS(l);
  if (paused) text = 'Pausa táctica · la horda no espera';
  else if (stalled(l)) text = `Frenado · la horda no espera${catchIn !== null ? ` · te alcanza en ${fmtDuration(catchIn * 1000)}` : ''}`;
  else if (catchIn !== null) text = `Perdés ${dec(-edgeMps(l))} m/s · te alcanza en ${fmtDuration(catchIn * 1000)}`;
  else if (l.gapM >= maxGapM(l.cfg)) {
    text = 'Ventaja máxima · sostené el ritmo';
    tone = 'text-ok';
  } else {
    text = `Ganás ${dec(Math.max(0, edgeMps(l)))} m/s · seguí así`;
    tone = 'text-ok';
  }
  return (
    <p className={`mt-1.5 text-[0.6875rem] font-bold uppercase tracking-[0.12em] short:mt-1 short:text-[0.625rem] short:tracking-[0.06em] ${tone}`} data-evac-trend>
      {text}
    </p>
  );
}

function ChaseHud({ l, paused = false }: { l: EvacLive; paused?: boolean }) {
  const critical = l.phase === 'CRITICAL';
  const over = isOver(l);
  const countdown = l.phase === 'COUNTDOWN';
  const secs = Math.max(0, Math.ceil((l.goAt - l.lastT) / 1000));
  return (
    <section
      className={`relative shrink-0 border border-l-4 border-line bg-panel p-3 short:p-2 ${BORDER[l.phase]} ${critical ? 'animate-evac-pulse bg-alert/10' : ''}`}
      data-evac-phase={l.phase}
      aria-label="Evacuación"
    >
      {/* solo el estado se anuncia (no los números de cada segundo) */}
      <p className="sr-only" aria-live="polite">
        {PHASE[l.phase]}
      </p>
      <div className="flex flex-wrap items-baseline justify-between gap-x-3" aria-hidden>
        <p className={`text-xs font-black uppercase tracking-[0.2em] ${TEXT[l.phase]}`}>{PHASE[l.phase]}</p>
        {!countdown && (
          <p className="text-[0.625rem] font-semibold uppercase tracking-[0.1em] text-dim short:hidden">
            Horda {dec(l.cfg.hordeSpeedKmh * l.surge)} km/h · vos {dec(l.speedMps * 3.6)} km/h
          </p>
        )}
      </div>
      {countdown ? (
        <div className="mt-1 flex items-center gap-3">
          <p className="text-[clamp(2.5rem,9dvh,4.5rem)] font-black leading-none tabular-nums text-active short:text-4xl" data-evac-countdown>
            {secs}
          </p>
          <p className="text-[0.6875rem] font-semibold uppercase leading-snug tracking-[0.1em] text-ink">
            Guardá el teléfono. La horda larga a {int(l.gapM)} m; el helicóptero espera a {dec(l.cfg.extractionDistanceKm)} km.
          </p>
        </div>
      ) : (
        <>
          <ChaseBar l={l} />
          <div className="mt-2 grid grid-cols-2 gap-3 short:mt-1">
            <Metric label="Horda" value={int(Math.max(0, l.gapM))} unit="M" tone={l.gapM < 100 || l.phase === 'CAUGHT' ? 'text-alert' : 'text-ink'} data="data-evac-gap" />
            <Metric label="Extracción" value={dec(leftM(l) / 1000, 2)} unit="KM" tone={l.phase === 'EXTRACTED' ? 'text-ok' : 'text-active'} data="data-evac-left" />
          </div>
          {over ? (
            <p className="mt-1.5 text-[0.6875rem] font-bold uppercase tracking-[0.12em] text-dim" data-evac-trend>
              Recorrido {dec(progressM(l) / 1000, 2)} de {dec(l.cfg.extractionDistanceKm)} km
            </p>
          ) : (
            <Trend l={l} paused={paused} />
          )}
        </>
      )}
    </section>
  );
}

/** En la vista de carrera, arriba de los números de siempre. */
export function EvacuationHud() {
  const l = useEvacLive();
  const run = useReadable(runStore);
  if (!l || l.sim) return null;
  return <ChaseHud l={l} paused={run.status === 'paused'} />;
}

/** En el informe de la carrera: cómo terminó la evacuación (la pantalla de cierre completa es el Parche E). */
export function EvacuationResult() {
  const l = useEvacLive();
  if (!l || l.sim || isLive(l)) return null;
  return <ChaseHud l={l} />;
}

/** Simulacro: misma física y mismo HUD, sin GPS y sin historial. */
export function EvacuationDrill() {
  const l = useEvacLive();
  const kmh = useDrillKmh();
  if (!l) return null;
  return (
    <Screen title="Simulacro">
      <p className="text-xs font-semibold uppercase tracking-[0.1em] text-dim">Evacuación simulada · sin GPS · no suma al historial</p>
      <ChaseHud l={l} />
      {isLive(l) ? (
        <>
          <Slider label="Tu velocidad simulada" value={kmh} min={0} max={18} step={0.5} display={`${dec(kmh)} km/h · ${fmtPace(kmh > 0 ? 3600 / kmh : null)}/km`} onChange={setDrillKmh} />
          <Button tone="ghost" onClick={() => endDrill()}>
            Terminar simulacro
          </Button>
        </>
      ) : (
        <Button size="lg" tone="brand" onClick={closeEvac}>
          Cerrar simulacro
        </Button>
      )}
    </Screen>
  );
}
