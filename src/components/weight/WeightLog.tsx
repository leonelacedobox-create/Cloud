import { useEffect, useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { IconClose } from '@/components/icons/Icons';
import { fmtDay } from '@/core/time/dates';
import { deleteWeight, type WeightEntry } from '@/state/weights';
import { dec } from '@/core/format/number';

export const WEIGHT_PAGE = 30;

/** Lista de pesajes (más reciente arriba) con variación respecto al anterior, paginada. */
export function WeightLog({ entries }: { entries: readonly WeightEntry[] }) {
  const [armed, setArmed] = useState<string | null>(null);
  const [shown, setShown] = useState(WEIGHT_PAGE);
  useEffect(() => {
    if (!armed) return;
    const t = setTimeout(() => setArmed(null), 3000);
    return () => clearTimeout(t);
  }, [armed]);

  // solo los últimos `shown` (con su variación contra el anterior, aunque ese no se muestre)
  const from = Math.max(0, entries.length - shown);
  const rows = entries
    .slice(from)
    .map((e, j) => ({ e, delta: from + j > 0 ? e.kg - entries[from + j - 1]!.kg : null }))
    .reverse();
  const rest = entries.length - rows.length;

  return (
    <HudFrame label={`Pesajes · ${entries.length}`} accent="line">
      {rows.length === 0 && <p className="text-xs uppercase tracking-[0.2em] text-dim">Sin registros.</p>}
      <ul>
        {rows.map(({ e, delta }) => (
          <li key={e.date} className="flex items-center gap-3 border-b border-line py-2 last:border-b-0">
            <span className="w-24 text-[0.6875rem] tracking-[0.1em] text-dim">{fmtDay(e.date)}</span>
            <span className="flex-1 text-base font-bold tabular-nums">{dec(e.kg)}</span>
            <span
              className={`w-16 text-right text-xs tabular-nums ${
                delta === null ? 'text-dim' : delta > 0 ? 'text-alert' : delta < 0 ? 'text-ok' : 'text-dim'
              }`}
            >
              {delta === null ? '—' : `${delta > 0 ? '+' : delta < 0 ? '−' : '±'}${dec(Math.abs(delta))}`}
            </span>
            <button
              type="button"
              onClick={() => (armed === e.date ? (deleteWeight(e.date), setArmed(null)) : setArmed(e.date))}
              className={`flex h-11 min-w-11 items-center justify-center px-2 text-[0.625rem] uppercase tracking-[0.15em] ${
                armed === e.date ? 'bg-alert text-void' : 'text-dim'
              }`}
              aria-label={armed === e.date ? 'Confirmar borrado' : `Borrar pesaje del ${fmtDay(e.date)}`}
            >
              {armed === e.date ? 'Borrar' : <IconClose width={16} height={16} />}
            </button>
          </li>
        ))}
      </ul>
      {rest > 0 && (
        <button type="button" onClick={() => setShown((n) => n + WEIGHT_PAGE)} className="mt-2 min-h-12 w-full border border-line text-[0.625rem] font-bold uppercase tracking-[0.2em] text-dim active:bg-void">
          Ver {Math.min(WEIGHT_PAGE, rest)} más · quedan {rest}
        </button>
      )}
    </HudFrame>
  );
}
