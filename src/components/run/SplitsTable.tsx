import { HudFrame } from '@/components/hud/HudFrame';
import { fmtDuration, fmtPace } from '@/core/run/format';
import { partialSplit, splitStreak, type Split } from '@/core/run/splits';
import { dec } from '@/core/format/number';

interface Props {
  splits: readonly Split[];
  points: readonly { e: number; d: number }[];
  totalMs: number;
}

/** Parciales km a km: mejor en verde, peor en rojo, barra relativa. */
export function SplitsTable({ splits, points, totalMs }: Props) {
  const partial = partialSplit(points, splits, totalMs);
  if (!splits.length && !partial) return null;
  const durs = splits.map((s) => s.durationMs);
  const best = Math.min(...durs);
  const worst = Math.max(...durs);
  const avg = durs.length ? durs.reduce((a, b) => a + b, 0) / durs.length : 0;
  const streak = splitStreak(splits);

  return (
    <HudFrame label={`Parciales · ${splits.length} km`} accent="line">
      {streak >= 2 && (
        <p className="mb-3 border-l-4 border-ok bg-void px-3 py-2 text-xs font-bold uppercase tracking-[0.12em] text-ok">
          Racha: {streak} km seguidos acelerando.
        </p>
      )}
      <table className="w-full text-xs tabular-nums">
        <thead>
          <tr className="hud-label text-left">
            <th className="pb-2 font-normal">KM</th>
            <th className="pb-2 font-normal">Ritmo</th>
            <th className="w-1/3 pb-2 font-normal" />
            <th className="pb-2 text-right font-normal">vs prom</th>
          </tr>
        </thead>
        <tbody>
          {splits.map((s) => {
            const tone = splits.length > 1 && s.durationMs === best ? 'text-ok' : splits.length > 1 && s.durationMs === worst ? 'text-alert' : 'text-ink';
            const bar = splits.length > 1 && s.durationMs === best ? 'bg-ok' : splits.length > 1 && s.durationMs === worst ? 'bg-alert' : 'bg-active';
            const diff = (s.durationMs - avg) / 1000;
            return (
              <tr key={s.km} className="border-t border-line">
                <td className="py-1.5 font-bold">{s.km}</td>
                <td className={`py-1.5 font-bold ${tone}`}>{fmtPace(s.durationMs / 1000)}</td>
                <td className="py-1.5">
                  <div className="h-2 bg-line">
                    <div className={`h-full ${bar}`} style={{ width: `${(best / s.durationMs) * 100}%` }} />
                  </div>
                </td>
                <td className={`py-1.5 text-right ${diff > 0 ? 'text-alert' : 'text-ok'}`}>
                  {splits.length > 1 ? `${Math.round(diff) > 0 ? '+' : Math.round(diff) < 0 ? '−' : '±'}${Math.abs(Math.round(diff))} s` : '—'}
                </td>
              </tr>
            );
          })}
          {partial && (
            <tr className="border-t border-line text-dim">
              <td className="py-1.5">{dec(partial.distM / 1000, 2)}</td>
              <td className="py-1.5">{fmtPace(partial.durationMs / 1000 / (partial.distM / 1000))}</td>
              <td className="py-1.5 text-[0.625rem] uppercase tracking-[0.15em]">parcial</td>
              <td className="py-1.5 text-right">{fmtDuration(partial.durationMs)}</td>
            </tr>
          )}
        </tbody>
      </table>
    </HudFrame>
  );
}
