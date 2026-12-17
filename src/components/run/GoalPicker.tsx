import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Field } from '@/components/ui/Field';
import { Toggle } from '@/components/ui/Toggle';
import { KcalPaceCalc } from './KcalPaceCalc';
import { parseDecimal } from '@/core/format/number';
import { GOAL_LABEL, GOAL_PRESETS, GOAL_UNIT, fmtGoal, goalFromUser, goalToUser, type GoalType } from '@/core/run/goal';
import { useStore } from '@/core/storage/persisted';
import { setSetting, settingsStore } from '@/state/settings';

type Mode = 'free' | GoalType;
const MODES: [Mode, string][] = [
  ['free', 'Libre'],
  ['distance', 'KM'],
  ['time', 'Tiempo'],
  ['kcal', 'Kcal'],
];

/** Objetivo de la sesión: por km, por tiempo o por calorías. */
export function GoalPicker() {
  const { goal, countdown } = useStore(settingsStore);
  const mode: Mode = goal?.type ?? 'free';
  const [custom, setCustom] = useState('');

  const pick = (m: Mode) => {
    setCustom('');
    setSetting('goal', m === 'free' ? null : goalFromUser(m, GOAL_PRESETS[m][1]!));
  };

  return (
    <HudFrame label="Meta de la sesión" accent={goal ? 'active' : 'line'}>
      <div className="grid grid-cols-4 gap-1" role="radiogroup">
        {MODES.map(([m, label]) => (
          <button
            key={m}
            type="button"
            role="radio"
            aria-checked={mode === m}
            onClick={() => pick(m)}
            className={`h-11 border text-[0.6875rem] font-bold uppercase tracking-[0.12em] ${mode === m ? 'border-active bg-active text-void' : 'border-line text-dim'}`}
          >
            {label}
          </button>
        ))}
      </div>
      {goal ? (
        <>
          <p className="mt-4 hud-label">{GOAL_LABEL[goal.type]} objetivo</p>
          <p className="text-5xl font-bold tabular-nums text-active">{fmtGoal(goal)}</p>
          <div className="mt-3 grid grid-cols-4 gap-1">
            {GOAL_PRESETS[goal.type].map((v) => (
              <button
                key={v}
                type="button"
                onClick={() => setSetting('goal', goalFromUser(goal.type, v))}
                className={`h-11 border text-xs font-bold tabular-nums ${goalToUser(goal) === v ? 'border-active text-active' : 'border-line text-dim'}`}
              >
                {v}
              </button>
            ))}
          </div>
          <Field
            className="mt-3"
            label={`Otro valor (${GOAL_UNIT[goal.type]})`}
            inputMode="decimal"
            value={custom}
            placeholder="—"
            onChange={(e) => {
              setCustom(e.target.value);
              const n = parseDecimal(e.target.value);
              if (n !== null && n > 0 && n < 10_000) setSetting('goal', goalFromUser(goal.type, n));
            }}
          />
          {goal.type === 'kcal' && <KcalPaceCalc kcal={goal.value} />}
          {goal.type === 'distance' && (
            <div className="mt-3">
              <Toggle
                label="Cuenta regresiva"
                hint="El número grande muestra lo que falta y la hora de llegada; aviso a 1 km, 500, 200 y 100 m"
                on={countdown}
                onChange={(v) => setSetting('countdown', v)}
              />
            </div>
          )}
        </>
      ) : (
        <p className="mt-3 text-xs uppercase tracking-[0.1em] text-dim">Sin meta. Sin excusa tampoco: corré hasta que duela.</p>
      )}
    </HudFrame>
  );
}
