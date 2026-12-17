import { HudFrame } from '@/components/hud/HudFrame';
import { IconArrowDown, IconArrowUp, IconFlat } from '@/components/icons/Icons';
import { trend, type Point } from '@/core/mission/trend';
import { falseDrop, falseDropText } from '@/core/mission/falseDrop';
import { dec } from '@/core/format/number';

const fmt = (d: number | null) => (d === null ? '—' : `${d > 0 ? '+' : d < 0 ? '−' : '±'}${dec(Math.abs(d))} KG`);
const tone = (d: number | null) => (d === null ? 'text-dim' : d > 0.05 ? 'text-alert' : d < -0.05 ? 'text-ok' : 'text-active');

/** Flecha verde abajo si bajaste, roja arriba + alerta si subiste. */
export function TrendIndicator({ points }: { points: readonly Point[] }) {
  const t = trend(points);
  const dir = t.direction;
  const accent = dir === 'up' ? 'alert' : dir === 'down' ? 'ok' : dir === 'flat' ? 'active' : 'line';
  const Icon = dir === 'up' ? IconArrowUp : dir === 'down' ? IconArrowDown : IconFlat;

  return (
    <HudFrame label="Tendencia" accent={accent}>
      <div className="flex items-center gap-4">
        <div
          className={`flex size-16 shrink-0 items-center justify-center border-2 ${
            dir === 'up' ? 'border-alert text-alert' : dir === 'down' ? 'border-ok text-ok' : 'border-line text-dim'
          }`}
        >
          <Icon width={36} height={36} strokeWidth={2.4} />
        </div>
        <dl className="grid flex-1 grid-cols-2 gap-2">
          <div>
            <dt className="hud-label">Último</dt>
            <dd className={`text-lg font-bold tabular-nums ${tone(t.lastDelta)}`}>{fmt(t.lastDelta)}</dd>
          </div>
          <div>
            <dt className="hud-label">7 días</dt>
            <dd className={`text-lg font-bold tabular-nums ${tone(t.weekDelta)}`}>{fmt(t.weekDelta)}</dd>
          </div>
        </dl>
      </div>
      {(() => {
        const f = falseDrop(points);
        if (!f) return null;
        const t = falseDropText(f);
        return (
          <p className="mt-3 border border-active bg-active/10 p-2 text-xs font-semibold uppercase leading-relaxed tracking-[0.06em] text-active">
            <b className="tracking-[0.15em]">⚠ {t.title}.</b> <span className="text-ink">{t.body}</span>
          </p>
        );
      })()}
      {dir === 'up' && (
        <p className="mt-3 border border-alert bg-alert/10 p-2 text-xs font-semibold uppercase tracking-[0.1em] text-alert">
          ⚠ Subiste. Hoy: déficit total y carrera obligatoria.
        </p>
      )}
      {dir === null && <p className="mt-3 text-xs uppercase tracking-[0.12em] text-dim">Necesito 2 pesajes para medir.</p>}
    </HudFrame>
  );
}
