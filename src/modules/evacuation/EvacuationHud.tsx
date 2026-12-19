import { Screen } from '@/components/layout/Screen';
import { Button } from '@/components/ui/Button';
import { Slider } from '@/components/ui/Slider';
import { dec, int } from '@/core/format/number';
import { fmtDuration, fmtPace } from '@/core/run/format';
import { useReadable } from '@/core/store/store';
import { runStore } from '@/state/run';
import { settingsStore } from '@/state/settings';
import { CHECKPOINTS } from './config';
import { catchInS, edgeMps, effMps, inFrenzy, inHotZone, isLive, isOver, leftM, maxGapM, progressM, stalled, type EvacLive, type EvacPhase } from './engine';
import { ChaseBar } from './ChaseBar';
import { DrillSummary, modsText } from './EvacuationSummary';
import { closeEvac, drillFrenzy, drillGpsLoss, endDrill, setDrillKmh, useDrillKmh, useDrillLostUntil, useEvacLive, useEvacNoSignal } from './session';
import { testEvacVoice } from './audioEngine';
import { radarWord } from './callouts';
import { storyOf } from './story';

/**
 * HUD de persecución (C2 0.0.102): barra Horda → Operador → Helicóptero, brecha y extracción en grande, tendencia
 * («te alcanzan en…»), pulso rojo bajo 50 m. Va arriba de los números de la carrera; el bloqueo anti-toque es el de
 * siempre (se activa solo en el «ya»). Con «reducir movimiento» el pulso queda en rojo fijo.
 * Extras (C2 0.0.105): frenesí y extracción caliente en el estado, puntos de control en la barra, carga pesada en las
 * velocidades y, sin radar, la horda en palabras («lejos», «cerca», «encima») en vez de metros.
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

/** Sin radar la horda va en palabras («ENCIMA» tiene que entrar en media pantalla de 320 px): más chica. */
const WORD = 'text-[clamp(1.25rem,4.5dvh,2rem)] uppercase low:text-xl';

function Metric({ label, value, unit, tone, data, size = BIG }: { label: string; value: string; unit: string; tone: string; data: string; size?: string }) {
  return (
    <div className="min-w-0 low:flex low:items-baseline low:gap-2" {...{ [data]: '' }}>
      <p className="text-[0.5625rem] font-semibold uppercase tracking-[0.2em] text-dim">{label}</p>
      <p className={`font-black leading-none tabular-nums ${size} ${tone}`}>
        {value}
        <span className="ml-1 text-xs font-bold text-dim">{unit}</span>
      </p>
    </div>
  );
}

/** Sin radar: la distancia a la horda en palabras. */
function band(gapM: number): { text: string; tone: string } {
  const w = radarWord(gapM);
  return { text: w.charAt(0).toUpperCase() + w.slice(1), tone: w === 'lejos' ? 'text-ink' : 'text-alert' };
}

/** Estado: el de siempre, o lo que la horda está haciendo ahora (frenesí, extracción caliente). */
function phaseText(l: EvacLive): string {
  if (!isLive(l) || l.phase === 'COUNTDOWN') return PHASE[l.phase];
  if (inFrenzy(l)) return `Frenesí · ${fmtDuration(Math.max(0, l.frenzyUntil! - l.clockS) * 1000)}`;
  if (inHotZone(l)) return 'Extracción caliente';
  return PHASE[l.phase];
}

/** Cómo viene la persecución: lo que hay que hacer, en una línea. */
function Trend({ l, paused, noSignal }: { l: EvacLive; paused: boolean; noSignal: boolean }) {
  let text: string;
  let tone = 'text-alert';
  const radar = !l.cfg.noRadarMode;
  const catchIn = radar ? catchInS(l) : null;
  if (paused) text = 'Pausa táctica · la horda no espera';
  else if (noSignal) text = 'Sin señal GPS · la horda no espera';
  else if (stalled(l)) text = `Frenado · la horda no espera${catchIn !== null ? ` · te alcanza en ${fmtDuration(catchIn * 1000)}` : ''}`;
  else if (!radar) {
    text = edgeMps(l) < 0 ? 'Sin radar · vas más lento que la horda' : 'Sin radar · guiate por la voz y el latido';
    tone = edgeMps(l) < 0 ? 'text-alert' : 'text-dim';
  } else if (catchIn !== null) text = `Perdés ${dec(-edgeMps(l))} m/s · te alcanza en ${fmtDuration(catchIn * 1000)}`;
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

function ChaseHud({ l, paused = false, noSignal = false }: { l: EvacLive; paused?: boolean; noSignal?: boolean }) {
  const critical = l.phase === 'CRITICAL';
  const over = isOver(l);
  const countdown = l.phase === 'COUNTDOWN';
  const secs = Math.max(0, Math.ceil((l.goAt - l.lastT) / 1000));
  const radar = !l.cfg.noRadarMode;
  const fast = isLive(l) && l.surge > 1;
  const story = storyOf(l.cfg, l.startedAt);
  // «Historia: La muestra» no se parte entre renglones (espacios duros)
  const mods = [modsText(l.cfg), story && `Historia: ${story.title}`.replace(/ /g, '\u00a0')].filter(Boolean).join(' · ');
  const gap = band(l.gapM);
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
        <p className={`text-xs font-black uppercase tracking-[0.2em] ${fast ? 'text-alert' : TEXT[l.phase]}`} data-evac-state>
          {phaseText(l)}
        </p>
        {!countdown && (
          <p className="text-[0.625rem] font-semibold uppercase tracking-[0.1em] text-dim short:hidden">
            Horda <span className={fast ? 'text-alert' : undefined}>{dec(l.cfg.hordeSpeedKmh * l.surge)}</span> km/h · vos {dec(l.speedMps * 3.6)}
            {l.cfg.heavyLoad ? ` (${dec(effMps(l) * 3.6)} con carga)` : ''} km/h
            {l.cfg.checkpoints ? ` · control ${l.cps}/${CHECKPOINTS.length}` : ''}
          </p>
        )}
      </div>
      {countdown ? (
        <div className="mt-1 flex items-center gap-3">
          <p className="text-[clamp(2.5rem,9dvh,4.5rem)] font-black leading-none tabular-nums text-active short:text-4xl" data-evac-countdown>
            {secs}
          </p>
          <div className="min-w-0">
            <p className="text-[0.6875rem] font-semibold uppercase leading-snug tracking-[0.1em] text-ink">
              Guardá el teléfono. La horda larga a {int(l.gapM)} m; el helicóptero espera a {dec(l.cfg.extractionDistanceKm)} km.
            </p>
            {mods && (
              <p className="mt-1 text-[0.625rem] font-bold uppercase tracking-[0.12em] text-active" data-evac-mods>
                {mods}
              </p>
            )}
          </div>
        </div>
      ) : (
        <>
          <ChaseBar l={l} />
          <div className="mt-2 grid grid-cols-2 gap-3 short:mt-1">
            {radar || over ? (
              <Metric label="Horda" value={int(Math.max(0, l.gapM))} unit="M" tone={l.gapM < 100 || l.phase === 'CAUGHT' ? 'text-alert' : 'text-ink'} data="data-evac-gap" />
            ) : (
              <Metric label="Horda · sin radar" value={gap.text} unit="" tone={gap.tone} data="data-evac-gap" size={WORD} />
            )}
            <Metric label="Extracción" value={dec(leftM(l) / 1000, 2)} unit="KM" tone={l.phase === 'EXTRACTED' ? 'text-ok' : 'text-active'} data="data-evac-left" />
          </div>
          {over ? (
            <p className="mt-1.5 text-[0.6875rem] font-bold uppercase tracking-[0.12em] text-dim" data-evac-trend>
              Recorrido {dec(progressM(l) / 1000, 2)} de {dec(l.cfg.extractionDistanceKm)} km
            </p>
          ) : (
            <Trend l={l} paused={paused} noSignal={noSignal} />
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
  const noSignal = useEvacNoSignal();
  if (!l || l.sim) return null;
  return <ChaseHud l={l} paused={run.status === 'paused'} noSignal={noSignal} />;
}

/** Simulacro: misma física y mismo HUD, sin GPS y sin historial. */
export function EvacuationDrill() {
  const l = useEvacLive();
  const kmh = useDrillKmh();
  const noSignal = useEvacNoSignal();
  if (!l) return null;
  return (
    <Screen title="Simulacro">
      <p className="text-xs font-semibold uppercase tracking-[0.1em] text-dim">Evacuación simulada · sin GPS · no suma al historial</p>
      {isLive(l) ? <ChaseHud l={l} noSignal={noSignal} /> : <DrillSummary l={l} />}
      {isLive(l) ? (
        <>
          <Slider label="Tu velocidad simulada" value={kmh} min={0} max={18} step={0.5} display={kmh > 0 ? `${dec(kmh)} km/h · ${fmtPace(3600 / kmh)}/km` : '0 km/h · quieto'} onChange={setDrillKmh} />
          {l.cfg.qaPanel && <QaPanel l={l} />}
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

/**
 * Panel de prueba (C2 0.0.105): solo en el simulacro y solo con «Panel de prueba» prendido en la hoja. Desata un
 * frenesí, corta el GPS simulado 15 s y prueba la voz, para ver el HUD y oír los avisos sin salir a correr.
 */
function QaPanel({ l }: { l: EvacLive }) {
  const lostUntil = useDrillLostUntil();
  const voice = useReadable(settingsStore).voice;
  const lostS = Math.max(0, Math.ceil((lostUntil - l.lastT) / 1000));
  const ready = l.phase !== 'COUNTDOWN';
  return (
    <section className="border border-dashed border-line p-3" aria-label="Panel de prueba" data-evac-qa>
      <p className="text-[0.5625rem] font-bold uppercase tracking-[0.25em] text-dim">Panel de prueba</p>
      <div className="mt-2 flex flex-col gap-2">
        <Button tone="ghost" disabled={!ready || inFrenzy(l)} onClick={drillFrenzy}>
          Forzar frenesí
        </Button>
        <Button tone="ghost" disabled={!ready || lostS > 0} onClick={() => drillGpsLoss(15)}>
          Cortar GPS 15 s
        </Button>
        <Button tone="ghost" onClick={() => testEvacVoice()}>
          Probar voz
        </Button>
      </div>
      <p className="mt-2 text-[0.625rem] font-semibold uppercase leading-relaxed tracking-[0.1em] text-dim" aria-live="polite">
        {lostS > 0 ? <span className="text-alert">GPS cortado (simulado) · vuelve en {lostS} s. </span> : null}
        {!ready ? 'El frenesí y el corte se habilitan en el «ya». ' : ''}
        {voice ? 'Tiempo de persecución ' + fmtDuration(l.clockS * 1000) + ` · frenesíes ${l.frenzies}.` : 'La voz está apagada en Correr: «Probar voz» no suena.'}
      </p>
    </section>
  );
}
