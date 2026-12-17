import { useMemo } from 'react';
import { fmtDuration, fmtKm } from '@/core/run/format';
import { fmtDelta } from '@/core/run/ghost';
import { decodeRoute } from '@/core/run/record';
import { pickReference, vsLast } from '@/core/run/vsLast';
import { useStore } from '@/core/storage/persisted';
import { fmtDay } from '@/core/time/dates';
import { runsStore } from '@/state/runs';
import { settingsStore } from '@/state/settings';

/** Contra tu carrera anterior a la misma distancia: no hay excusa para correr peor que la última vez. */
export function VsLastLine({ distanceM, elapsedMs }: { distanceM: number; elapsedMs: number }) {
  const runs = useStore(runsStore);
  const on = useStore(settingsStore).vsLast;
  const ref = useMemo(() => (on ? pickReference(runs) : null), [runs, on]);
  const pts = useMemo(() => (ref ? decodeRoute(ref.route) : []), [ref]);
  if (!ref) return null;
  const v = vsLast(pts, distanceM, elapsedMs);
  if (!v) return null;
  const label = `vs ${fmtDay(ref.date).slice(0, 5)} · ${fmtKm(ref.distanceM, 1)} km`;
  if (v.kind === 'beyond')
    return (
      <div className="mt-2 flex items-center justify-between border-l-4 border-ok bg-void px-3 py-1.5" data-vslast="beyond">
        <span className="hud-label">{label}</span>
        <span className="text-sm font-bold uppercase tabular-nums tracking-[0.1em] text-ok">+{fmtKm(v.extraM)} km más</span>
      </div>
    );
  const ahead = v.deltaS <= 0;
  return (
    <div className={`mt-2 flex items-center justify-between border-l-4 bg-void px-3 py-1.5 ${ahead ? 'border-ok' : 'border-alert'}`} data-vslast={ahead ? 'ahead' : 'behind'}>
      <span className="hud-label">{label}</span>
      <span className={`text-lg font-bold tabular-nums ${ahead ? 'text-ok' : 'text-alert'}`}>
        {fmtDelta(v.deltaS)} <span className="text-[0.625rem] tracking-[0.2em]">{ahead ? 'ADELANTE' : 'ATRÁS'}</span>
      </span>
      <span className="sr-only">La carrera anterior terminó en {fmtDuration(ref.durationMs)}.</span>
    </div>
  );
}
