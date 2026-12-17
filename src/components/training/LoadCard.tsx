import { HudFrame } from '@/components/hud/HudFrame';
import { LEVEL_TEXT, NO_REST_DAYS, RATIO, type LoadLevel } from '@/core/training/load';
import { useLoadStatus } from '@/state/load';
import { dec } from '@/core/format/number';

const TONE: Record<LoadLevel, string> = { building: 'text-dim', low: 'text-active', ok: 'text-ok', caution: 'text-active', overload: 'text-alert' };
const ACCENT = { building: 'line', low: 'active', ok: 'ok', caution: 'active', overload: 'alert' } as const;
const MAX = 2;
const pct = (v: number) => `${(Math.min(MAX, v) / MAX) * 100}%`;

export function LoadCard() {
  const st = useLoadStatus();
  const alert = st.level === 'overload' || st.noRest;
  return (
    <HudFrame label="Carga y fatiga" accent={st.noRest ? 'alert' : ACCENT[st.level]}>
      <div className="flex items-end justify-between gap-3" data-load={st.level}>
        <div>
          <span className="hud-label">Aguda / crónica</span>
          <p className={`text-4xl font-black leading-none tabular-nums ${TONE[st.level]}`}>{st.ratio === null ? '—' : dec(st.ratio, 2)}</p>
        </div>
        <p className={`max-w-[60%] text-right text-[0.6875rem] font-bold uppercase leading-snug tracking-[0.08em] ${TONE[st.level]}`}>{LEVEL_TEXT[st.level]}</p>
      </div>
      <div
        className="relative mt-3 h-3"
        role="meter"
        aria-label="Relación de carga aguda sobre crónica"
        aria-valuemin={0}
        aria-valuemax={MAX}
        aria-valuenow={st.ratio ?? 0}
        aria-valuetext={st.ratio === null ? 'sin datos' : `${dec(st.ratio, 2)}: ${LEVEL_TEXT[st.level]}`}
      >
        <div className="absolute inset-y-0 left-0 bg-line" style={{ width: pct(RATIO.low) }} />
        <div className="absolute inset-y-0 bg-ok/40" style={{ left: pct(RATIO.low), width: `calc(${pct(RATIO.caution)} - ${pct(RATIO.low)})` }} />
        <div className="absolute inset-y-0 bg-active/40" style={{ left: pct(RATIO.caution), width: `calc(${pct(RATIO.overload)} - ${pct(RATIO.caution)})` }} />
        <div className="absolute inset-y-0 right-0 bg-alert/40" style={{ left: pct(RATIO.overload) }} />
        {st.ratio !== null && <div className="absolute -inset-y-1 w-1 -translate-x-1/2 bg-ink" style={{ left: pct(st.ratio) }} aria-hidden />}
      </div>
      <div className="mt-1 flex justify-between text-[0.5625rem] tabular-nums text-dim" aria-hidden>
        <span>0</span>
        <span>{RATIO.low}</span>
        <span>{RATIO.caution}</span>
        <span>{RATIO.overload}</span>
        <span>{MAX}+</span>
      </div>
      <dl className="mt-3 grid grid-cols-3 gap-2">
        <Cell k="7 días" v={String(st.acute)} />
        <Cell k="Prom. semanal" v={String(st.chronic)} />
        <Cell k={`Seguidos · máx ${NO_REST_DAYS}`} v={String(st.streak)} tone={st.noRest ? 'text-alert' : st.streak >= NO_REST_DAYS - 1 ? 'text-active' : 'text-ink'} />
      </dl>
      {alert && (
        <p className="mt-3 border border-alert bg-alert/10 px-3 py-2 text-[0.6875rem] font-bold uppercase tracking-[0.1em] text-alert" role="status" data-load-alert>
          {st.noRest ? `${st.streak} días seguidos sin descanso. Mañana: descanso activo, no otro día a fondo.` : 'Cortá la escalada: hoy suave o descanso activo.'}
        </p>
      )}
    </HudFrame>
  );
}

function Cell({ k, v, tone = 'text-ink' }: { k: string; v: string; tone?: string }) {
  return (
    <div>
      <dt className="hud-label">{k}</dt>
      <dd className={`text-lg font-bold tabular-nums ${tone}`}>{v}</dd>
    </div>
  );
}
