import { useEffect } from 'react';
import { Screen } from '@/components/layout/Screen';
import { GpsSignal } from '@/components/run/GpsSignal';
import { LiveRunHud } from '@/components/run/LiveRunHud';
import { RunSummaryCard } from '@/components/run/RunSummaryCard';
import { summarize } from '@/core/run/summary';
import { useMission } from '@/state/mission';
import { Button } from '@/components/ui/Button';
import { HoldButton } from '@/components/ui/HoldButton';
import { useReadable } from '@/core/store/store';
import { acquireGps } from '@/state/gps';
import { discardSession, finishSession, pauseSession, resumeSession, runStore, startSession } from '@/state/run';

export function RunScreen() {
  const s = useReadable(runStore);
  const kg = useMission()?.currentKg ?? 80;
  // Mientras la pantalla está abierta, el GPS se mantiene caliente para fijar señal antes de salir.
  useEffect(() => acquireGps(), []);

  return (
    <Screen title="Correr">
      {s.status === 'idle' && <GpsSignal />}
      {(s.status === 'running' || s.status === 'paused') && <LiveRunHud />}
      {s.status === 'finished' && <RunSummaryCard sum={summarize(s, kg)} />}
      {s.status === 'idle' && (
        <Button size="lg" tone="ok" onClick={() => startSession()}>
          Iniciar carrera
        </Button>
      )}
      {s.status === 'running' && (
        <div className="grid grid-cols-2 gap-3">
          <HoldButton tone="active" holdMs={1000} onConfirm={() => pauseSession()}>
            Pausar
          </HoldButton>
          <HoldButton tone="alert" holdMs={2000} onConfirm={() => finishSession()}>
            Finalizar
          </HoldButton>
        </div>
      )}
      {s.status === 'paused' && (
        <div className="grid grid-cols-2 gap-3">
          <Button size="lg" tone="ok" className="h-16" onClick={() => resumeSession()}>
            Reanudar
          </Button>
          <HoldButton tone="alert" holdMs={2000} onConfirm={() => finishSession()}>
            Finalizar
          </HoldButton>
        </div>
      )}
      {s.status === 'finished' && (
        <Button size="lg" tone="ghost" onClick={discardSession}>
          Cerrar informe
        </Button>
      )}
    </Screen>
  );
}
