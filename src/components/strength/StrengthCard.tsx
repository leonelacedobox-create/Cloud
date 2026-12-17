import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { fmtDuration } from '@/core/run/format';
import { useStore } from '@/core/storage/persisted';
import { EXERCISE_IDS, EXERCISES, strengthDay, STRENGTH_MIN_EQ } from '@/core/strength/strength';
import { dayKey } from '@/core/time/dates';
import { strengthStore } from '@/state/strength';
import { StrengthSheet } from '@/screens/lazy';
import { Tick } from '@/components/ui/Tick';
import { int } from '@/core/format/number';

/** Resumen de fuerza del día y acceso a la consola. Con ≥100 equivalentes cuenta como entrenamiento. */
export function StrengthCard({ kg }: { kg: number }) {
  const sets = useStore(strengthStore);
  const [open, setOpen] = useState(false);
  const d = strengthDay(sets, dayKey());
  const pct = Math.min(1, d.eq / STRENGTH_MIN_EQ);

  return (
    <HudFrame label="Fuerza · hoy" accent={d.valid ? 'ok' : d.sets ? 'active' : 'line'}>
      <dl className="grid grid-cols-2 gap-2 min-[300px]:grid-cols-4" data-stats4>
        {EXERCISE_IDS.map((id) => {
          const v = d.byEx[id];
          return (
            <div key={id}>
              <dt className="hud-label">{EXERCISES[id].short}</dt>
              <dd className={`text-lg font-bold tabular-nums ${v ? 'text-ink' : 'text-dim'}`}>{EXERCISES[id].mode === 'time' ? fmtDuration(v * 1000) : v}</dd>
            </div>
          );
        })}
      </dl>
      <div className="mt-3 flex justify-between text-[0.625rem] uppercase tracking-[0.15em]">
        <span className={d.valid ? 'font-bold text-ok' : 'text-dim'}>{d.valid ? '✔ Cuenta como entrenamiento' : `${STRENGTH_MIN_EQ} reps eq. = día entrenado`}</span>
        <span className="tabular-nums text-ink">
          <Tick value={Math.round(d.eq)} format={int} />/{STRENGTH_MIN_EQ}
        </span>
      </div>
      <div className="mt-1 h-1.5 bg-line">
        <div className={`bar-fill h-full ${d.valid ? 'bg-ok' : 'bg-active'}`} style={{ width: `${pct * 100}%` }} />
      </div>
      <Button className="mt-3" tone="ghost" onClick={() => setOpen(true)}>
        {d.sets ? 'Continuar sesión' : 'Iniciar sesión de fuerza'}
      </Button>
      <StrengthSheet open={open} onClose={() => setOpen(false)} kg={kg} />
    </HudFrame>
  );
}
