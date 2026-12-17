import { useEffect, useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { IconClose } from '@/components/icons/Icons';
import { fmtDay } from '@/core/time/dates';
import { deleteWeight, type WeightEntry } from '@/state/weights';

/** Lista de pesajes (más reciente arriba) con variación respecto al anterior. */
export function WeightLog({ entries }: { entries: readonly WeightEntry[] }) {
  const [armed, setArmed] = useState<string | null>(null);
  useEffect(() => {
    if (!armed) return;
    const t = setTimeout(() => setArmed(null), 3000);
    return () => clearTimeout(t);
  }, [armed]);

  const rows = entries.map((e, i) => ({ e, delta: i > 0 ? e.kg - entries[i - 1]!.kg : null })).reverse();

  return (
    <HudFrame label={`Pesajes · ${entries.length}`} accent="line">
      {rows.length === 0 && <p className="text-xs uppercase tracking-[0.2em] text-dim">Sin registros.</p>}
      <ul>
        {rows.map(({ e, delta }) => (
          <li key={e.date} className="flex items-center gap-3 border-b border-line py-2 last:border-b-0">
            <span className="w-24 text-[0.6875rem] tracking-[0.1em] text-dim">{fmtDay(e.date)}</span>
            <span className="flex-1 text-base font-bold tabular-nums">{e.kg.toFixed(1)}</span>
            <span
              className={`w-16 text-right text-xs tabular-nums ${
                delta === null ? 'text-mute' : delta > 0 ? 'text-alert' : delta < 0 ? 'text-ok' : 'text-dim'
              }`}
            >
              {delta === null ? '—' : `${delta > 0 ? '+' : delta < 0 ? '−' : '±'}${Math.abs(delta).toFixed(1)}`}
            </span>
            <button
              type="button"
              onClick={() => (armed === e.date ? (deleteWeight(e.date), setArmed(null)) : setArmed(e.date))}
              className={`flex h-9 items-center justify-center px-2 text-[0.625rem] uppercase tracking-[0.15em] ${
                armed === e.date ? 'bg-alert text-void' : 'text-mute'
              }`}
              aria-label={armed === e.date ? 'Confirmar borrado' : `Borrar pesaje del ${fmtDay(e.date)}`}
            >
              {armed === e.date ? 'Borrar' : <IconClose width={16} height={16} />}
            </button>
          </li>
        ))}
      </ul>
    </HudFrame>
  );
}
