import { useState } from 'react';
import { Field } from '@/components/ui/Field';
import { parseDecimal } from '@/core/format/number';
import { fmtPace } from '@/core/run/format';
import { kcalPlan, walkAlternative } from '@/core/run/kcalPace';
import { useStore } from '@/core/storage/persisted';
import { useMission } from '@/state/mission';
import { setSetting, settingsStore } from '@/state/settings';

const MINUTES = [20, 30, 45, 60];

/** Meta en kcal + minutos disponibles → km y ritmo. «Usar como liebre» lo deja fijado para la carrera. */
export function KcalPaceCalc({ kcal }: { kcal: number }) {
  const kg = useMission()?.currentKg ?? 80;
  const { targetPaceS } = useStore(settingsStore);
  const [min, setMin] = useState(30);
  const [txt, setTxt] = useState('');
  const plan = kcalPlan(kcal, kg, min);
  const walk = walkAlternative(kcal, kg);
  if (!plan) return null;
  const pace = plan.mode === 'impossible' ? null : Math.round(plan.paceS);
  return (
    <div className="mt-3 border border-line bg-void p-3" data-kcalplan={plan.mode}>
      <p className="hud-label mb-2">Calculadora · ¿en cuánto tiempo?</p>
      <div className="grid grid-cols-4 gap-1" role="group" aria-label="Minutos disponibles">
        {MINUTES.map((m) => (
          <button
            key={m}
            type="button"
            aria-pressed={min === m && !txt}
            onClick={() => {
              setTxt('');
              setMin(m);
            }}
            className={`h-11 border text-xs font-bold tabular-nums ${min === m && !txt ? 'border-active text-active' : 'border-line text-dim'}`}
          >
            {m}′
          </button>
        ))}
      </div>
      <Field
        className="mt-2"
        label="Otros minutos"
        inputMode="numeric"
        value={txt}
        placeholder="—"
        onChange={(e) => {
          setTxt(e.target.value);
          const n = parseDecimal(e.target.value);
          if (n !== null && n >= 5 && n <= 600) setMin(Math.round(n));
        }}
      />
      <p className="mt-3 text-sm font-bold uppercase leading-snug tracking-[0.08em]" role="status">
        {plan.mode === 'impossible' ? (
          <span className="text-alert">
            {Math.round(kcal)} kcal en {min} min pide menos de 3:00/km. Imposible: hacen falta al menos {plan.minMinutes} min ({plan.km.toFixed(1)} km).
          </span>
        ) : plan.mode === 'easy' ? (
          <span className="text-ok">
            Te sobra tiempo: {plan.km.toFixed(1)} km trotando suave ({fmtPace(plan.paceS)}/km) en {plan.minutes} min.
          </span>
        ) : (
          <span className="text-ink">
            <span className="text-active">{plan.km.toFixed(1)} km</span> a <span className="text-active">{fmtPace(plan.paceS)}/km</span> en {min} min.
          </span>
        )}
      </p>
      {walk && plan.mode !== 'impossible' && (
        <p className="mt-1 text-[0.625rem] uppercase tracking-[0.12em] text-dim">
          Caminando: {walk.km.toFixed(1)} km, ~{walk.minutes} min. Correr rinde el doble por km.
        </p>
      )}
      {pace !== null && (
        <button
          type="button"
          onClick={() => setSetting('targetPaceS', Math.min(1200, Math.max(120, pace)))}
          aria-pressed={targetPaceS === pace}
          className={`mt-3 min-h-11 w-full border text-[0.6875rem] font-bold uppercase tracking-[0.15em] ${targetPaceS === pace ? 'border-ok text-ok' : 'border-active text-active'}`}
        >
          {targetPaceS === pace ? `✔ Liebre a ${fmtPace(pace)}/km` : `Usar ${fmtPace(pace)}/km como liebre`}
        </button>
      )}
    </div>
  );
}
