import { useEffect } from 'react';
import { Screen } from '@/components/layout/Screen';
import { LazyRunMap } from '@/components/map/LazyRunMap';
import { GhostPicker } from '@/components/run/GhostPicker';
import { GoalPicker } from '@/components/run/GoalPicker';
import { GpsSignal } from '@/components/run/GpsSignal';
import { LiveRunHud } from '@/components/run/LiveRunHud';
import { RunSummaryCard } from '@/components/run/RunSummaryCard';
import { SplitsTable } from '@/components/run/SplitsTable';
import { computeSplits } from '@/core/run/splits';
import { Button } from '@/components/ui/Button';
import { HoldButton } from '@/components/ui/HoldButton';
import { Toggle } from '@/components/ui/Toggle';
import { HudFrame } from '@/components/hud/HudFrame';
import { useStore } from '@/core/storage/persisted';
import { useReadable } from '@/core/store/store';
import { summarize } from '@/core/run/summary';
import { acquireGps, gpsStore } from '@/state/gps';
import { useMission } from '@/state/mission';
import { discardSession, finishSession, pauseSession, resumeSession, runStore, startSession } from '@/state/run';
import { setSetting, settingsStore } from '@/state/settings';

export function RunScreen() {
  const s = useReadable(runStore);
  // Mientras la pantalla está abierta, el GPS se mantiene caliente para fijar señal antes de salir.
  useEffect(() => acquireGps(), []);

  if (s.status === 'running' || s.status === 'paused') return <LiveLayout />;

  return (
    <Screen title="Correr">
      {s.status === 'idle' && (
        <>
          <GpsSignal />
          <GoalPicker />
          <GhostPicker />
          <PreRunOptions />
          <Button size="lg" tone="ok" className="h-16" onClick={() => startSession()}>
            Iniciar carrera
          </Button>
        </>
      )}
      {s.status === 'finished' && <Finished />}
    </Screen>
  );
}

function PreRunOptions() {
  const st = useStore(settingsStore);
  return (
    <HudFrame label="Opciones de sesión" accent="line">
      <Toggle
        label="Auto-pausa"
        hint="Pausa sola si frenás >5 s (semáforo) o caminás muy lento"
        on={st.autoPause}
        onChange={(v) => setSetting('autoPause', v)}
      />
      <Toggle label="Mapa en carrera" hint="Apagado ahorra batería" on={st.mapInRun} onChange={(v) => setSetting('mapInRun', v)} />
      <Toggle label="Voz por km" hint="Kilómetro y ritmo en voz alta" on={st.voice} onChange={(v) => setSetting('voice', v)} />
      <Toggle label="Pitido por km" on={st.beep} onChange={(v) => setSetting('beep', v)} />
      <Toggle label="Vibración por km" on={st.vibrate} onChange={(v) => setSetting('vibrate', v)} />
    </HudFrame>
  );
}

/** Vista en carrera: sin scroll. Números arriba, mapa flexible, controles al pulgar. */
function LiveLayout() {
  const s = useReadable(runStore);
  const gps = useReadable(gpsStore);
  const { mapInRun } = useStore(settingsStore);

  return (
    <div className="flex h-full flex-col gap-3 p-3">
      <LiveRunHud />
      <div className="relative min-h-0 flex-1">
        {mapInRun ? (
          <LazyRunMap points={s.points} position={gps.last} live className="h-full" targetPaceS={s.targetPaceS} />
        ) : (
          <div className="flex h-full items-center justify-center border border-dashed border-line text-[10px] uppercase tracking-[0.25em] text-mute">
            Mapa apagado · ahorro de batería
          </div>
        )}
        <button
          type="button"
          onClick={() => setSetting('mapInRun', !mapInRun)}
          className="absolute bottom-2 left-2 z-[500] border border-line bg-void px-3 py-2 text-[10px] font-bold uppercase tracking-[0.2em] text-dim"
        >
          Mapa {mapInRun ? 'off' : 'on'}
        </button>
      </div>
      <div className="grid shrink-0 grid-cols-2 gap-3">
        {s.status === 'running' ? (
          <HoldButton tone="active" holdMs={1000} onConfirm={() => pauseSession()}>
            Pausar
          </HoldButton>
        ) : (
          <Button size="lg" tone="ok" className="h-16" onClick={() => resumeSession()}>
            Reanudar
          </Button>
        )}
        <HoldButton tone="alert" holdMs={2000} onConfirm={() => finishSession()}>
          Finalizar
        </HoldButton>
      </div>
    </div>
  );
}

function Finished() {
  const s = useReadable(runStore);
  const kg = useMission()?.currentKg ?? 80;
  return (
    <>
      <RunSummaryCard sum={summarize(s, kg)} />
      {s.points.length > 1 && <LazyRunMap points={s.points} className="h-72" targetPaceS={s.targetPaceS} />}
      <SplitsTable splits={computeSplits(s.points)} points={s.points} totalMs={s.activeMs} />
      <Button size="lg" tone="ghost" onClick={discardSession}>
        Cerrar informe
      </Button>
    </>
  );
}
