import { useReadable } from '@/core/store/store';
import { kcalFromTrack } from '@/core/run/calories';
import { avgPace, currentPace, elapsedMs } from '@/core/run/engine';
import { useMission } from '@/state/mission';
import { fmtDuration, fmtKm, fmtPace } from '@/core/run/format';
import { useNow } from '@/core/time/useNow';
import { gpsStore } from '@/state/gps';
import { runStore } from '@/state/run';
import { SignalBars } from './GpsSignal';

function Big({ label, value, unit, tone = 'text-ink', size = 'text-6xl' }: { label: string; value: string; unit?: string; tone?: string; size?: string }) {
  return (
    <div className="flex flex-col">
      <span className="hud-label">{label}</span>
      <span className={`font-bold leading-none tabular-nums tracking-tight ${size} ${tone}`}>
        {value}
        {unit && <span className="ml-1 text-base font-semibold text-dim">{unit}</span>}
      </span>
    </div>
  );
}

/** Números gigantes para leer al sol y en movimiento. */
export function LiveRunHud() {
  const s = useReadable(runStore);
  const gps = useReadable(gpsStore);
  const now = useNow(500).getTime();
  const el = s.status === 'finished' ? s.activeMs : elapsedMs(s, now);
  const paused = s.status === 'paused';
  const kg = useMission()?.currentKg ?? 80;
  const kcal = kcalFromTrack(s.points, kg);

  return (
    <section className={`border bg-panel p-4 ${paused ? 'border-active' : 'border-line'}`}>
      <div className="mb-4 flex items-center justify-between">
        <span className={`text-xs font-bold uppercase tracking-[0.3em] ${paused ? 'animate-blink text-active' : s.status === 'running' ? 'text-ok' : 'text-dim'}`}>
          ■ {s.status === 'running' ? 'En carrera' : paused ? 'Pausa' : s.status === 'finished' ? 'Finalizada' : 'Listo'}
        </span>
        <span className="flex items-center gap-2 text-[10px] text-dim">
          ±{gps.last ? Math.round(gps.last.acc) : '--'}m <SignalBars acc={gps.last?.acc ?? null} />
        </span>
      </div>
      <Big label="Distancia" value={fmtKm(s.distanceM)} unit="KM" size="text-[7rem]" tone={paused ? 'text-active' : 'text-ink'} />
      <div className="mt-5 grid grid-cols-2 gap-4 border-t border-line pt-4">
        <Big label="Tiempo" value={fmtDuration(el)} size="text-5xl" />
        <Big label="Ritmo actual" value={fmtPace(s.status === 'running' ? currentPace(s.points) : null)} unit="/KM" size="text-5xl" tone="text-active" />
      </div>
      <div className="mt-4 grid grid-cols-3 gap-3 border-t border-line pt-3">
        <Big label="Ritmo prom." value={fmtPace(avgPace(s.distanceM, el))} size="text-2xl" />
        <Big label="Kcal" value={String(Math.round(kcal))} size="text-2xl" tone="text-ok" />
        <Big label="GPS ok/desc" value={`${s.points.length}/${s.rejected.accuracy + s.rejected.speed + s.rejected.stale}`} size="text-2xl" tone="text-dim" />
      </div>
    </section>
  );
}
