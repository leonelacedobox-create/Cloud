import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Field } from '@/components/ui/Field';
import { Toggle } from '@/components/ui/Toggle';
import { fmtPace, parsePace } from '@/core/run/format';
import { useStore } from '@/core/storage/persisted';
import { setSetting, settingsStore } from '@/state/settings';

/** Configura el ritmo objetivo de la liebre virtual. */
export function GhostPicker() {
  const { targetPaceS } = useStore(settingsStore);
  const [txt, setTxt] = useState(targetPaceS ? fmtPace(targetPaceS) : '6:00');
  const [err, setErr] = useState<string | null>(null);

  return (
    <HudFrame label="Liebre virtual" accent={targetPaceS ? 'active' : 'line'}>
      <Toggle
        label="Correr contra la liebre"
        hint="Te dice si vas adelante o atrás de tu ritmo objetivo"
        on={targetPaceS !== null}
        onChange={(v) => setSetting('targetPaceS', v ? (parsePace(txt) ?? 360) : null)}
      />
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
