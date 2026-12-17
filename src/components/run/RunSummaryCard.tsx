import type { ReactNode } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { fmtDuration, fmtKm, fmtPace, kmh } from '@/core/run/format';
import { verdict, type RunSummary } from '@/core/run/summary';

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
        <Stat label="Vel. máxima" value={kmh(sum.maxSpeedMs).toFixed(1)} unit="KM/H" />
        <Stat label="Kcal borradas" value={Math.round(sum.kcal)} tone="text-ok" />
      </div>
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
