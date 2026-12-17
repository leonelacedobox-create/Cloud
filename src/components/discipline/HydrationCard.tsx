import { HudFrame } from '@/components/hud/HudFrame';
import { waterGoalMl } from '@/core/discipline/checklist';
import { hydration, WATER_STEP_ML } from '@/core/discipline/hydration';
import { useStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import { useNow } from '@/core/time/useNow';
import { addWater, daysStore, getDay } from '@/state/days';
import { notify } from '@/state/notify';
import { weightAt, weightsStore } from '@/state/weights';
import { Tick } from '@/components/ui/Tick';
import { dec, int } from '@/core/format/number';

const L = (ml: number) => dec(ml / 1000, 2);

/** Hidratación: vasos de 250 ml en azul, el atraso según la hora en celeste. */
export function HydrationCard({ fallbackKg }: { fallbackKg: number }) {
  const now = useNow(60_000);
  const days = useStore(daysStore);
  const weights = useStore(weightsStore);
  const today = dayKey(now);
  const ml = getDay(days, today).waterMl;
  const goal = waterGoalMl(weightAt(weights, today, fallbackKg));
  const h = hydration(ml, goal, now);
  const cells = Math.max(1, Math.round(goal / WATER_STEP_ML));
  const filled = Math.min(cells, Math.floor(ml / WATER_STEP_ML));
  const due = Math.min(cells, Math.floor(h.expected / WATER_STEP_ML));
  const add = (d: number) => {
    addWater(d);
    if (ml < goal && ml + d >= goal) notify({ key: 'water', tone: 'water', title: 'Objetivo de agua cumplido', body: `${L(ml + d)} L hoy` });
  };
  const accent = h.status === 'done' ? 'ok' : h.status === 'behind' ? 'alert' : 'active';

  return (
    <HudFrame label="Hidratación" accent={accent}>
      <div className="flex items-end justify-between">
        <p className="text-4xl font-bold leading-none tabular-nums text-water">
          <Tick value={ml} format={L} unit={250} />
          <span className="ml-1 text-sm text-dim">/ {L(goal)} L</span>
        </p>
        <p className="text-right text-[0.625rem] uppercase tracking-[0.15em] text-dim">
          A esta hora
          <br />
          <span className="text-ink">{L(h.expected)} L</span>
        </p>
      </div>

      <div
        className="mt-4 flex h-6 gap-0.5"
        role="meter"
        aria-label="Agua tomada"
        aria-valuemin={0}
        aria-valuemax={goal}
        aria-valuenow={ml}
        aria-valuetext={`${L(ml)} de ${L(goal)} litros`}
      >
        {Array.from({ length: cells }, (_, i) => (
          <span
            key={i}
            className={`flex-1 ${
              i < filled
                ? h.status === 'done'
                  ? 'bg-water-lite'
                  : 'bg-water'
                : i < due
                  ? 'border border-water-lite bg-water-lite/25'
                  : 'border border-line bg-void'
            }`}
          />
        ))}
      </div>
      <ul className="mt-2 flex gap-4 text-[0.5625rem] uppercase tracking-[0.15em] text-dim">
        <li className="flex items-center gap-1.5">
          <span className="size-2 bg-water" /> Tomado
        </li>
        <li className="flex items-center gap-1.5">
          <span className="size-2 border border-water-lite bg-water-lite/25" /> Atraso por hora
        </li>
      </ul>

      <p
        className={`mt-3 text-[0.625rem] font-semibold uppercase tracking-[0.15em] ${
          h.status === 'done' ? 'text-ok' : h.status === 'behind' ? 'text-alert' : 'text-dim'
        }`}
      >
        {h.status === 'done'
          ? '✔ Objetivo de agua cumplido.'
          : h.status === 'behind'
            ? `⚠ Atraso: ${int(h.deficit)} ml. Tomá ahora, no a la noche.`
            : `Faltan ${int(h.remaining)} ml.`}
      </p>

      <div className="mt-3 grid grid-cols-[1fr_1fr_auto] gap-2">
        <button type="button" onClick={() => add(250)} className="min-h-12 border border-water text-xs font-bold uppercase tracking-[0.2em] text-water active:bg-water active:text-void">
          +250 ml
        </button>
        <button type="button" onClick={() => add(500)} className="min-h-12 border border-water-lite text-xs font-bold uppercase tracking-[0.2em] text-water-lite active:bg-water-lite active:text-void">
          +500 ml
        </button>
        <button type="button" aria-label="Quitar 250 ml" onClick={() => addWater(-250)} disabled={ml <= 0} className="min-h-12 w-12 border border-line text-base text-dim disabled:opacity-40">
          −
        </button>
      </div>
    </HudFrame>
  );
}
