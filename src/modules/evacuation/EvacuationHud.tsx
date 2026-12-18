import { Screen } from '@/components/layout/Screen';
import { Button } from '@/components/ui/Button';
import { Slider } from '@/components/ui/Slider';
import { dec, int } from '@/core/format/number';
import { fmtPace } from '@/core/run/format';
import { useReadable } from '@/core/store/store';
import { runStore } from '@/state/run';
import { isLive, leftM, type EvacLive, type EvacPhase } from './engine';
import { closeEvac, endDrill, setDrillKmh, useDrillKmh, useEvacLive } from './session';

/**
 * Lectura de la evacuación (C2 0.0.101, versión mínima del Parche B): estado, brecha y distancia al helicóptero.
 * El HUD completo (barra Horda → Operador → Helicóptero, pulso rojo, bloqueo) llega en el Parche C.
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
const TONE: Record<EvacPhase, string> = {
  IDLE: 'border-line text-dim',
  COUNTDOWN: 'border-active text-active',
  ACTIVE: 'border-active text-active',
  CRITICAL: 'border-alert text-alert',
  EXTRACTED: 'border-ok text-ok',
  CAUGHT: 'border-alert text-alert',
  ABORTED: 'border-line text-dim',
};

function Readout({ l, paused = false }: { l: EvacLive; paused?: boolean }) {
  const countdown = l.phase === 'COUNTDOWN';
  const secs = Math.max(0, Math.ceil((l.goAt - l.lastT) / 1000));
  return (
    <div className={`shrink-0 border-l-4 bg-panel px-3 py-2 ${TONE[l.phase]}`} role="status" aria-live="polite" data-evac-phase={l.phase}>
      <p className="text-xs font-bold uppercase tracking-[0.15em]">
        {PHASE[l.phase]}
        {countdown && ` · salida en ${secs} s`}
      </p>
      {countdown ? (
        <p className="mt-1 text-[0.625rem] font-semibold uppercase tracking-[0.1em] text-ink">
          La horda larga a {int(l.gapM)} m · helicóptero a {dec(l.cfg.extractionDistanceKm)} km
        </p>
      ) : (
        <>
          <p className="mt-1 flex flex-wrap gap-x-4 text-sm font-bold uppercase tabular-nums text-ink">
            <span data-evac-gap>Horda a {int(l.gapM)} m</span>
            <span data-evac-left>Helicóptero a {dec(leftM(l) / 1000, 2)} km</span>
          </p>
          <p className="text-[0.625rem] font-semibold uppercase tracking-[0.1em] text-dim short:hidden">
            Horda {dec(l.cfg.hordeSpeedKmh * l.surge)} km/h · vos {dec(l.speedMps * 3.6)} km/h
          </p>
        </>
      )}
      {paused && isLive(l) && <p className="mt-1 text-[0.625rem] font-bold uppercase tracking-[0.15em] text-alert">Pausa táctica: la horda no espera</p>}
    </div>
  );
}

/** En la vista de carrera, arriba de los números de siempre. */
export function EvacuationHud() {
  const l = useEvacLive();
  const run = useReadable(runStore);
  if (!l || l.sim) return null;
  return <Readout l={l} paused={run.status === 'paused'} />;
}

/** En el informe de la carrera: cómo terminó la evacuación (la pantalla de cierre completa es el Parche E). */
export function EvacuationResult() {
  const l = useEvacLive();
  if (!l || l.sim || isLive(l)) return null;
  return <Readout l={l} />;
}

/** Simulacro: misma física, sin GPS y sin historial. */
export function EvacuationDrill() {
  const l = useEvacLive();
  const kmh = useDrillKmh();
  if (!l) return null;
  return (
    <Screen title="Simulacro">
      <p className="text-xs font-semibold uppercase tracking-[0.1em] text-dim">Evacuación simulada · sin GPS · no suma al historial</p>
      <Readout l={l} />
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
