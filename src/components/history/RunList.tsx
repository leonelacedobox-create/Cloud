import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { fmtDuration, fmtKm, fmtSpeed } from '@/core/run/format';
import { useStore } from '@/core/storage/persisted';
import { settingsStore } from '@/state/settings';
import type { RunRecord } from '@/core/run/record';
import { fmtDay } from '@/core/time/dates';

/** Filas por página: con cientos de carreras, renderizar todo frena el cambio de pestaña. */
export const PAGE = 25;

/** Lista de carreras guardadas, más reciente arriba, paginada. */
export function RunList({ runs, onOpen }: { runs: readonly RunRecord[]; onOpen?: (id: string) => void }) {
  const unit = useStore(settingsStore).speedUnit;
  const [shown, setShown] = useState(PAGE);
  const list = runs.slice(Math.max(0, runs.length - shown)).reverse();
  const rest = Math.max(0, runs.length - shown);
  const totalKm = runs.reduce((a, r) => a + r.distanceM, 0) / 1000;
  return (
    <HudFrame label={`Carreras · ${runs.length} · ${totalKm.toFixed(1)} km`} accent="line">
      {list.length === 0 && <p className="text-xs uppercase tracking-[0.2em] text-dim">Sin carreras. El historial no se llena solo.</p>}
      <ul>
        {list.map((r) => (
          <li key={r.id} className="border-b border-line last:border-b-0">
            <button type="button" onClick={() => onOpen?.(r.id)} className="flex w-full items-center gap-3 py-3 text-left active:bg-void">
              <span className="shrink-0 whitespace-nowrap">
                <span className="block text-[0.6875rem] tracking-[0.05em] text-dim">{fmtDay(r.date).slice(0, 5)}</span>
                <span className="block text-[0.5625rem] uppercase tracking-[0.2em] text-dim">{r.source === 'manual' ? 'Manual' : r.intervals ? 'Interv.' : 'GPS'}</span>
              </span>
              <span className="min-w-0 flex-1 whitespace-nowrap text-xl font-bold tabular-nums">
                {fmtKm(r.distanceM)}
                <span className="ml-1 text-[0.625rem] text-dim">KM</span>
              </span>
              {/* ritmo arriba, duración abajo: una sola columna angosta que entra con letra grande */}
              <span className="flex shrink-0 flex-col items-end whitespace-nowrap text-xs tabular-nums">
                <span className="text-active">
                  {fmtSpeed(r.avgPaceS, unit)}
                  {unit === 'kmh' && <span className="ml-0.5 text-[0.5625rem] text-dim">KM/H</span>}
                </span>
                <span className="text-dim">{fmtDuration(r.durationMs)}</span>
              </span>
            </button>
          </li>
        ))}
      </ul>
      {rest > 0 && (
        <button type="button" onClick={() => setShown((n) => n + PAGE)} className="mt-2 min-h-12 w-full border border-line text-[0.625rem] font-bold uppercase tracking-[0.2em] text-dim active:bg-void">
          Ver {Math.min(PAGE, rest)} más · quedan {rest}
        </button>
      )}
    </HudFrame>
  );
}
