import { HudFrame } from '@/components/hud/HudFrame';
import { fmtDuration, fmtKm, fmtSpeed, speedUnitLabel } from '@/core/run/format';
import { bestLap, lapRows, type Lap } from '@/core/run/laps';
import { useStore } from '@/core/storage/persisted';
import { settingsStore } from '@/state/settings';

/** Tabla de vueltas manuales (con la última abierta hasta el final de la carrera). */
export function LapsTable({ laps, endMs, endM }: { laps: readonly Lap[]; endMs: number; endM: number }) {
  const unit = useStore(settingsStore).speedUnit;
  const rows = lapRows(laps, { e: endMs, d: endM });
  if (!rows.length) return null;
  const best = bestLap(rows);
  return (
    <HudFrame label={`Vueltas · ${laps.length} marcadas`} accent="line">
      <table className="w-full text-sm tabular-nums" data-laps>
        <thead>
          <tr className="hud-label text-left">
            <th className="py-1 font-normal">#</th>
            <th className="py-1 text-right font-normal">Tiempo</th>
            <th className="py-1 text-right font-normal">Km</th>
            <th className="py-1 text-right font-normal">{unit === 'kmh' ? 'Km/h' : 'Ritmo'}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((r) => (
            <tr key={r.n} className={`border-t border-line ${r.n === best ? 'text-ok' : r.open ? 'text-dim' : ''}`}>
              <td className="py-1.5">
                {r.n}
                {r.open ? ' (fin)' : r.n === best ? ' ★' : ''}
              </td>
              <td className="py-1.5 text-right">{fmtDuration(r.ms)}</td>
              <td className="py-1.5 text-right">{fmtKm(r.m)}</td>
              <td className="py-1.5 text-right">
                {fmtSpeed(r.paceS, unit)}
                <span className="sr-only"> {speedUnitLabel(unit)}</span>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </HudFrame>
  );
}
