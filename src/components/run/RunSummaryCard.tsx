import type { ReactNode } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { avgKmh, fmtDuration, fmtKm, fmtKmh, fmtPace, kmh } from '@/core/run/format';
import { timeBreakdown } from '@/core/run/moving';
import { verdict, type RunSummary } from '@/core/run/summary';
import { int, pct } from '@/core/format/number';

function Stat({ label, value, unit, tone = 'text-ink' }: { label: string; value: ReactNode; unit?: string; tone?: string }) {
  return (
    <div className="border border-line bg-void p-3">
      <p className="hud-label">{label}</p>
      <p className={`mt-1 text-3xl font-bold leading-none tabular-nums ${tone}`}>
        {value}
        {unit && <span className="ml-1 text-xs text-dim">{unit}</span>}
      </p>
    </div>
  );
}

const TONE = { ok: 'text-ok border-ok', active: 'text-active border-active', alert: 'text-alert border-alert' } as const;

/** Estadísticas finales de la sesión. */
export function RunSummaryCard({ sum, children }: { sum: RunSummary; children?: ReactNode }) {
  const v = verdict(sum);
  const d = new Date(sum.startedAt);
  return (
    <HudFrame label={`Informe de carrera · ${d.toLocaleDateString('es-AR')} ${d.toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hour12: false })}`} accent={v.tone}>
      <p className="hud-label">Distancia</p>
      <p className="text-7xl font-bold leading-none tabular-nums">
        {fmtKm(sum.distanceM)}
        <span className="ml-2 text-base text-dim">KM</span>
      </p>
      <div className="mt-4 grid grid-cols-2 gap-2">
        <Stat label="Tiempo activo" value={fmtDuration(sum.durationMs)} />
        <Stat label="Ritmo promedio" value={fmtPace(sum.avgPaceS)} unit="/KM" tone="text-active" />
        <Stat
          label="Vel. media"
          value={
            <span data-avgkmh>
              {fmtKmh(avgKmh(sum.distanceM, sum.durationMs))}
              <span className="ml-1 text-xs text-dim">KM/H</span>
              <span className="mt-1 block text-xs font-semibold text-dim">máx {fmtKmh(sum.maxSpeedMs > 0 ? kmh(sum.maxSpeedMs) : null)}</span>
            </span>
          }
        />
        <Stat label="Kcal borradas" value={int(sum.kcal)} tone="text-ok" />
      </div>
      {sum.movingMs !== null && <TimeSplit sum={sum} movingMs={sum.movingMs} />}
      {sum.elevGainM !== null && (
        <p className="mt-2 flex justify-between border border-line bg-void px-3 py-2 text-sm font-bold tabular-nums" data-elev>
          <span className="hud-label">Desnivel</span>
          <span>
            <span className="text-active">▲ +{sum.elevGainM} m</span>
            <span className="ml-3 text-dim">▼ −{sum.elevLossM ?? 0} m</span>
          </span>
        </p>
      )}
      {sum.pauses > 0 && <p className="mt-2 hud-label">Pausas: {sum.pauses}</p>}
      <p className={`mt-4 border-l-4 bg-void p-3 text-xs font-semibold uppercase leading-relaxed tracking-[0.08em] ${TONE[v.tone]}`}>{v.text}</p>
      {children}
    </HudFrame>
  );
}

/** Total (reloj de pared) vs en movimiento: lo que se fue en semáforos y charlas queda a la vista. */
function TimeSplit({ sum, movingMs }: { sum: RunSummary; movingMs: number }) {
  const b = timeBreakdown(sum.endedAt - sum.startedAt, sum.durationMs, movingMs);
  const movPace = sum.distanceM >= 50 && b.movingMs > 0 ? b.movingMs / 1000 / (sum.distanceM / 1000) : null;
  const tone = b.movingPct >= 90 ? 'text-ok' : b.movingPct >= 75 ? 'text-active' : 'text-alert';
  return (
    <div className="mt-2 border border-line bg-void p-3" data-timesplit>
      <div className="grid grid-cols-3 gap-2 text-center">
        <div>
          <p className="hud-label">Total</p>
          <p className="text-lg font-bold tabular-nums">{fmtDuration(b.totalMs)}</p>
        </div>
        <div>
          <p className="hud-label">En movim.</p>
          <p className={`text-lg font-bold tabular-nums ${tone}`}>{fmtDuration(b.movingMs)}</p>
        </div>
        <div>
          <p className="hud-label">Parado</p>
          <p className={`text-lg font-bold tabular-nums ${b.stoppedMs > 0 ? 'text-alert' : 'text-dim'}`}>{fmtDuration(b.stoppedMs)}</p>
        </div>
      </div>
      <div className="mt-2 h-1.5 bg-line" role="img" aria-label={`${b.movingPct}% del tiempo en movimiento`}>
        <div className={`h-full ${tone.replace('text-', 'bg-')}`} style={{ width: `${b.movingPct}%` }} />
      </div>
      <p className="mt-2 text-[0.625rem] uppercase tracking-[0.12em] text-dim">
        {pct(b.movingPct)} en movimiento{movPace !== null ? ` · ritmo en movimiento ${fmtPace(movPace)}/km` : ''}
        {b.movingPct < 75 ? ' · demasiado tiempo quieto' : ''}
      </p>
    </div>
  );
}
