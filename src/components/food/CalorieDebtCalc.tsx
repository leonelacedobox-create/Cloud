import { useId, useState } from 'react';
import { calorieDebt, fmtPace, usualPace } from '@/core/mission/calorieDebt';
import { useStore } from '@/core/storage/persisted';
import { runsStore } from '@/state/runs';
import { dec, int } from '@/core/format/number';

const QUICK = [150, 300, 500, 800];
const fmt1 = (v: number) => dec(v);

/** Deuda de hoy: kcal excedidas → km y minutos de trote a tu ritmo habitual. */
export function CalorieDebtLine({ excess, kg }: { excess: number; kg: number }) {
  const runs = useStore(runsStore);
  const d = calorieDebt(excess, kg, usualPace(runs));
  if (!d.km) return null;
  return (
    <div className="mt-3 border border-alert bg-alert/10 p-2 text-xs font-semibold uppercase tracking-[0.08em] text-alert" role="status">
      <p className="font-black tracking-[0.15em]">Deuda calórica · +{int(d.kcal)} kcal</p>
      <p className="mt-1 text-ink">
        Pagala hoy: <b className="text-alert">{fmt1(d.km)} km</b> de trote ≈ <b className="text-alert">{d.minutes} min</b> a {fmtPace(d.paceS)}/km
        {d.ownPace ? ' (tu ritmo)' : ' (ritmo base)'}.
      </p>
    </div>
  );
}

/** Calculadora: ¿cuánto hay que correr para quemar esto? Antes de comerlo. */
export function CalorieDebtCalc({ kg }: { kg: number }) {
  const runs = useStore(runsStore);
  const [open, setOpen] = useState(false);
  const [kcal, setKcal] = useState('');
  const id = useId();
  const n = Math.min(5000, Math.max(0, Math.round(Number(kcal.replace(',', '.')) || 0)));
  const d = calorieDebt(n, kg, usualPace(runs));
  return (
    <div className="mt-3 border-t border-line pt-3">
      <button type="button" aria-expanded={open} aria-controls={id} onClick={() => setOpen((v) => !v)} className="flex min-h-11 w-full items-center justify-between py-1 text-left hud-caption">
        <span>Calculadora de deuda</span>
        <span aria-hidden className="text-brand">{open ? '−' : '+'}</span>
      </button>
      {open && (
        <div id={id} className="mt-2">
          <p className="text-[0.6875rem] uppercase tracking-[0.1em] text-dim">Antes de comerlo: lo que cuesta en la calle.</p>
          <div className="mt-2 flex items-center gap-2">
            <label className="flex min-w-0 flex-1 items-center border border-line bg-void px-3 focus-within:border-brand">
              <span className="sr-only">Kilocalorías</span>
              <input
                inputMode="numeric"
                value={kcal}
                onChange={(e) => setKcal(e.target.value.replace(/[^\d]/g, '').slice(0, 4))}
                placeholder="kcal"
                className="min-w-0 flex-1 bg-transparent py-2 text-lg font-bold text-ink outline-none placeholder:font-normal placeholder:text-dim"
              />
              <span className="pl-2 text-xs font-semibold uppercase tracking-[0.2em] text-dim">kcal</span>
            </label>
          </div>
          <div className="mt-2 flex flex-wrap gap-2">
            {QUICK.map((q) => (
              <button key={q} type="button" onClick={() => setKcal(String(q))} className={`border px-2 py-1 text-xs font-bold tabular-nums ${n === q ? 'border-brand text-brand' : 'border-line text-dim'}`}>
                {q}
              </button>
            ))}
          </div>
          <p className="mt-3 text-sm font-bold uppercase tracking-[0.06em]" aria-live="polite">
            {d.km ? (
              <>
                <span className="text-alert">{fmt1(d.km)} km</span> <span className="text-dim">de trote ≈</span> <span className="text-alert">{d.minutes} min</span>{' '}
                <span className="text-xs text-dim">a {fmtPace(d.paceS)}/km{d.ownPace ? ' · tu ritmo' : ' · ritmo base'}</span>
              </>
            ) : (
              <span className="text-dim">Cargá las kcal para ver la deuda.</span>
            )}
          </p>
        </div>
      )}
    </div>
  );
}
