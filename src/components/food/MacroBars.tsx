import type { Macros } from '@/core/food/macros';
import { int } from '@/core/format/number';

const ROWS = [
  { k: 'p', label: 'Proteína', floor: true },
  { k: 'c', label: 'Carbos', floor: false },
  { k: 'f', label: 'Grasa', floor: false },
] as const;

/**
 * Macros del día vs. objetivo. Proteína es piso (verde al cumplir);
 * carbos y grasa son techo (rojo al pasarse).
 */
export function MacroBars({ totals, targets }: { totals: Macros; targets: Macros }) {
  return (
    <dl className="grid grid-fit-18 gap-3">
      {ROWS.map(({ k, label, floor }) => {
        const v = totals[k];
        const t = targets[k];
        const pct = t > 0 ? Math.min(1, v / t) : 0;
        const met = floor && v >= t;
        const over = !floor && v > t;
        const tone = met ? 'bg-ok' : over ? 'bg-alert' : 'bg-active';
        const txt = met ? 'text-ok' : over ? 'text-alert' : 'text-ink';
        return (
          <div key={k}>
            <dt className="hud-label">{label}</dt>
            <dd className={`text-sm font-bold tabular-nums ${txt}`}>
              {int(v)}
              <span className="text-[0.625rem] font-normal text-dim">/{t} g</span>
              <div className="mt-1 h-1.5 bg-line" role="meter" aria-label={label} aria-valuemin={0} aria-valuemax={t} aria-valuenow={Math.round(v)}>
                <div className={`bar-fill h-full ${tone}`} style={{ width: `${pct * 100}%` }} />
              </div>
            </dd>
          </div>
        );
      })}
    </dl>
  );
}
