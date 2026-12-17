import { useEffect, useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Field } from '@/components/ui/Field';
import { Toggle } from '@/components/ui/Toggle';
import { usualPace } from '@/core/mission/calorieDebt';
import { fmtPace, parsePace } from '@/core/run/format';
import { pacePresets } from '@/core/run/paceTarget';
import { runsStore } from '@/state/runs';
import { useStore } from '@/core/storage/persisted';
import { setSetting, settingsStore } from '@/state/settings';

/** Configura el ritmo objetivo de la liebre virtual. */
export function GhostPicker() {
  const { targetPaceS } = useStore(settingsStore);
  const [txt, setTxt] = useState(targetPaceS ? fmtPace(targetPaceS) : '6:00');
  const [err, setErr] = useState<string | null>(null);
  // Si otro lado fija el ritmo (calculadora de kcal), el campo lo refleja.
  useEffect(() => {
    if (targetPaceS !== null) setTxt((t) => (parsePace(t) === targetPaceS ? t : fmtPace(targetPaceS)));
  }, [targetPaceS]);
  const runs = useStore(runsStore);
  const presets = pacePresets(usualPace(runs));
  const pick = (p: number) => {
    setTxt(fmtPace(p));
    setErr(null);
    setSetting('targetPaceS', p);
  };

  return (
    <HudFrame label="Ritmo objetivo · liebre" accent={targetPaceS ? 'active' : 'line'}>
      <Toggle
        label="Correr con ritmo objetivo"
        hint="El ritmo en pantalla se pone verde en objetivo y rojo si vas lento; la liebre marca cuánto le sacás"
        on={targetPaceS !== null}
        onChange={(v) => setSetting('targetPaceS', v ? (parsePace(txt) ?? 360) : null)}
      />
      {targetPaceS !== null && (
        <div className="mt-3 grid grid-cols-3 gap-2" role="group" aria-label="Atajos de ritmo objetivo">
          {presets.map((p) => (
            <button
              key={p.paceS}
              type="button"
              aria-pressed={targetPaceS === p.paceS}
              onClick={() => pick(p.paceS)}
              className={`min-h-11 border px-1 text-xs font-bold tabular-nums tracking-[0.08em] ${targetPaceS === p.paceS ? 'border-active bg-active text-void' : 'border-line text-dim'}`}
            >
              {fmtPace(p.paceS)}
              {p.label && <span className="block text-[0.625rem] font-semibold uppercase tracking-[0.12em]">{p.label}</span>}
            </button>
          ))}
        </div>
      )}
      {targetPaceS !== null && (
        <Field
          className="mt-3"
          label="Ritmo objetivo (min:seg por km)"
          inputMode="numeric"
          value={txt}
          suffix="/KM"
          error={err}
          onChange={(e) => {
            setTxt(e.target.value);
            const p = parsePace(e.target.value);
            if (p !== null && p >= 120 && p <= 1200) {
              setErr(null);
              setSetting('targetPaceS', p);
            } else setErr('Formato M:SS entre 2:00 y 20:00.');
          }}
        />
      )}
    </HudFrame>
  );
}
