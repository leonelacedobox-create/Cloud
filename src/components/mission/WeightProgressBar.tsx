import { HudFrame } from '@/components/hud/HudFrame';
import { clampPct, progressPct } from '@/core/mission/progress';
import { Tick } from '@/components/ui/Tick';
import { dec } from '@/core/format/number';

interface Props {
  start: number;
  current: number;
  target: number;
}

/** Barra brutalista: inicial → actual → objetivo, con % exacto. */
export function WeightProgressBar({ start, current, target }: Props) {
  const pct = progressPct(start, current, target);
  const w = clampPct(pct);
  const regress = pct < 0;
  const done = pct >= 100;
  const tone = regress ? 'text-alert' : done ? 'text-ok' : 'text-active';
  const fill = regress ? 'bg-alert' : done ? 'bg-ok' : 'bg-active';

  return (
    <HudFrame label="Progreso de peso" accent={regress ? 'alert' : done ? 'ok' : 'active'}>
      <div className="flex items-end justify-between">
        <span className={`text-5xl font-bold leading-none tabular-nums ${tone}`}>
          <Tick value={pct} format={(v) => dec(v)} unit={0.1} />
          <span className="ml-1 text-2xl">%</span>
        </span>
        <span className="text-right text-[0.625rem] uppercase tracking-[0.2em] text-dim">
          {regress ? 'Retroceso' : done ? 'Objetivo alcanzado' : 'Completado'}
          <br />
          <span className="text-ink">
            {dec(Math.max(0, start - current))} / {dec(start - target)} KG
          </span>
        </span>
      </div>

      <div className="relative mt-5 h-6 border border-line bg-void" role="progressbar" aria-label="Progreso hacia el peso meta" aria-valuenow={Math.round(w)} aria-valuemin={0} aria-valuemax={100}>
        <div className={`bar-fill h-full ${fill}`} style={{ width: `${w}%` }} />
        {[25, 50, 75].map((t) => (
          <span key={t} className="absolute inset-y-0 w-px bg-mute" style={{ left: `${t}%` }} aria-hidden />
        ))}
        <span
          className="absolute -top-1.5 -bottom-1.5 w-0.5 bg-ink"
          style={{ left: `calc(${w}% - 1px)` }}
          aria-hidden
        />
      </div>

      <div className="mt-2 grid grid-cols-3 text-[0.625rem] uppercase tracking-[0.15em]">
        <span className="text-dim">
          Inicio
          <br />
          <b className="text-ink">{dec(start)}</b>
        </span>
        <span className="text-center text-dim">
          Actual
          <br />
          <b className={tone}>{dec(current)}</b>
        </span>
        <span className="text-right text-dim">
          Objetivo
          <br />
          <b className="text-ok">{dec(target)}</b>
        </span>
      </div>
    </HudFrame>
  );
}
