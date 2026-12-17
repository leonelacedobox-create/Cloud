import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { macroTargets, sumMacros } from '@/core/food/macros';
import { dayBudget } from '@/core/mission/budget';
import { dailyBudget } from '@/core/mission/metabolism';
import { useStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import { daysStore, eatenKcal, getDay } from '@/state/days';
import { useActivity } from '@/state/exercise';
import type { MissionView } from '@/state/mission';
import { FoodSheet } from './FoodSheet';
import { MacroBars } from './MacroBars';
import { shieldOn } from '@/core/discipline/weekendShield';
import { limitFor, useDiscipline } from '@/state/ledger';
import { settingsStore, shieldFromOf } from '@/state/settings';
import { CalorieDebtCalc, CalorieDebtLine } from './CalorieDebtCalc';
import { Tick } from '@/components/ui/Tick';
import { dec, int } from '@/core/format/number';

/** Presupuesto calórico de hoy: baja al comer, sube al entrenar. */
export function CalorieBudgetBar({ m }: { m: MissionView }) {
  const days = useStore(daysStore);
  const settings = useStore(settingsStore);
  const disc = useDiscipline();
  const [open, setOpen] = useState(false);
  const today = dayKey();
  const act = useActivity(today);
  const bio = m.profile.bio;
  if (!bio) return null;

  const lb = disc ? limitFor(today, disc.src) : null;
  const shield = shieldOn(today, shieldFromOf(settings));
  const limit = lb?.limit ?? dailyBudget(m.currentKg, bio, m.plan.dailyDeficitKcal).dailyLimit;
  const log = getDay(days, today);
  const b = dayBudget(Math.round(limit), eatenKcal(log), Math.round(act.kcal));
  const targets = macroTargets(m.profile.targetWeight, Math.round(limit));
  const scale = Math.max(b.available, b.eaten, 1);
  const pct = (v: number) => `${(v / scale) * 100}%`;

  return (
    <HudFrame label={shield ? 'Presupuesto calórico · hoy · escudo' : 'Presupuesto calórico · hoy'} accent={b.over ? 'alert' : 'active'}>
      <div className="flex items-end justify-between">
        <div>
          <p className="hud-label">{b.over ? 'Excedido' : 'Disponible'}</p>
          <p className={`text-5xl font-bold leading-none tabular-nums ${b.over ? 'text-alert' : 'text-active'}`}>
            <Tick value={Math.abs(Math.round(b.remaining))} format={(v) => String(Math.round(v))} />
            <span className="ml-1 text-sm text-dim">KCAL</span>
          </p>
        </div>
        <p className="text-right text-[0.625rem] uppercase tracking-[0.15em] text-dim">
          {int(b.eaten)} / {int(b.available)}
        </p>
      </div>

      <div className="relative mt-4 h-5 border border-line bg-void" aria-hidden>
        <div className="absolute inset-y-0 left-0 border-r border-dashed border-ok/60 bg-ok/10" style={{ left: pct(b.limit), width: pct(b.burned) }} />
        <div className={`bar-fill absolute inset-y-0 left-0 ${b.over ? 'bg-alert' : 'bg-active'}`} style={{ width: pct(Math.min(b.eaten, scale)) }} />
        <div className="absolute -inset-y-1 w-0.5 bg-ink" style={{ left: pct(b.limit) }} />
      </div>

      <dl className="mt-3 grid grid-cols-3 gap-2 text-[0.625rem] uppercase tracking-[0.15em]">
        <div>
          <dt className="text-dim">Límite</dt>
          <dd className="text-sm font-bold text-ink">{int(b.limit)}</dd>
        </div>
        <div>
          <dt className="text-dim">+ Entreno</dt>
          <dd className="text-sm font-bold text-ok">{int(b.burned)}</dd>
        </div>
        <div className="text-right">
          <dt className="text-dim">− Comido</dt>
          <dd className={`text-sm font-bold ${b.over ? 'text-alert' : 'text-ink'}`}>{int(b.eaten)}</dd>
        </div>
      </dl>

      {lb && (lb.adjust > 0 || lb.shield > 0) && (
        <p className="mt-2 text-[0.625rem] uppercase tracking-[0.12em] text-dim">
          Base {int(lb.base)}
          {lb.adjust > 0 && <span className="text-alert"> − deuda {int(lb.adjust)}</span>}
          {lb.shield > 0 && <span className="text-active"> − escudo {int(lb.shield)}</span>}
          {' '}= {int(lb.limit)}
          {lb.floored && <span className="text-ok"> (piso {int(lb.floor)})</span>}
        </p>
      )}
      <div className="mt-4 border-t border-line pt-3">
        <MacroBars totals={sumMacros(log.food)} targets={targets} />
      </div>

      <p className={`mt-3 text-xs uppercase tracking-[0.15em] ${act.runs || act.strength.sets ? 'text-ok' : 'text-alert'}`}>
        {act.runs || act.strength.sets
          ? [
              act.runs ? `Hoy: ${dec(act.km, 2)} km · ${act.runs} carrera${act.runs > 1 ? 's' : ''}` : 'Hoy: 0 km',
              act.strength.sets ? `fuerza +${int(act.strength.kcal)} kcal` : null,
              `total +${int(act.kcal)} kcal`,
            ]
              .filter(Boolean)
              .join(' · ')
          : 'Hoy: 0 km. El presupuesto no se amplía solo.'}
      </p>
      {b.over && <CalorieDebtLine excess={-b.remaining} kg={m.currentKg} />}
      <CalorieDebtCalc kg={m.currentKg} />
      <Button className="mt-3" tone="ghost" onClick={() => setOpen(true)}>
        + Registrar comida
      </Button>
      <FoodSheet open={open} onClose={() => setOpen(false)} targets={targets} />
    </HudFrame>
  );
}
