import { useState } from 'react';
import { Button } from '@/components/ui/Button';
import { Field } from '@/components/ui/Field';
import { Sheet } from '@/components/ui/Sheet';
import { parseDecimal } from '@/core/format/number';
import { validateWeight } from '@/core/mission/validate';
import { dayKey } from '@/core/time/dates';
import { notify } from '@/state/notify';
import { falseDrop, falseDropText } from '@/core/mission/falseDrop';
import { logWeight, weightsStore } from '@/state/weights';
import { milestones, newlyReached } from '@/core/mission/milestones';
import { missionStartDay } from '@/state/ledger';
import { profileStore } from '@/state/profile';
import { settingsStore } from '@/state/settings';

interface Props {
  open: boolean;
  onClose: () => void;
  lastKg: number;
}

/** Registro rápido: valor precargado con el último peso, ajuste con ±0.1. */
export function WeightEntrySheet({ open, onClose, lastKg }: Props) {
  return (
    <Sheet open={open} onClose={onClose} title="Pesaje de hoy">
      {open && <Form onDone={onClose} lastKg={lastKg} />}
    </Sheet>
  );
}

function Form({ onDone, lastKg }: { onDone: () => void; lastKg: number }) {
  const [val, setVal] = useState(lastKg.toFixed(1));
  const [err, setErr] = useState<string | null>(null);
  const n = parseDecimal(val);

  const bump = (d: number) => setVal(((n ?? lastKg) + d).toFixed(1));
  const save = () => {
    const e = validateWeight(n);
    if (e) return setErr(e);
    const kg = Math.round(n! * 10) / 10;
    const prof = profileStore.get();
    const step = settingsStore.get().milestoneStep;
    const msOf = () => (prof ? milestones(weightsStore.get(), prof.startWeight, prof.targetWeight, missionStartDay(prof), step) : []);
    const before = msOf();
    logWeight(kg, dayKey());
    const hit = newlyReached(before, msOf()).pop();
    const d = Math.round((kg - lastKg) * 10) / 10;
    notify({
      key: 'weight',
      tone: d > 0 ? 'alert' : 'ok',
      title: `Peso registrado · ${kg.toFixed(1)} kg`,
      body: d === 0 ? 'Sin cambios. Apretá el déficit.' : d > 0 ? `+${d.toFixed(1)} kg. Hoy: déficit total y carrera.` : `−${Math.abs(d).toFixed(1)} kg. Seguí así.`,
    });
    const f = falseDrop(weightsStore.get());
    if (hit)
      notify({
        key: 'milestone',
        tone: 'ok',
        log: true,
        ms: 10_000,
        title: hit.final ? 'Meta alcanzada' : `Hito ${hit.n} cruzado · −${hit.lostKg.toFixed(1).replace('.', ',')} kg`,
        body: hit.final ? 'Llegaste al peso objetivo. Ahora sostenelo.' : `${hit.kg.toFixed(1).replace('.', ',')} kg en ${hit.tookDays} días. El próximo ya corre.`,
      });
    if (f && f.to === dayKey()) notify({ key: 'falsedrop', tone: 'active', log: true, quiet: true, ms: 12_000, ...falseDropText(f) });
    onDone();
  };

  return (
    <div className="flex flex-col gap-4">
      <Field
        label="Peso en ayunas"
        big
        inputMode="decimal"
        value={val}
        onChange={(e) => {
          setVal(e.target.value);
          setErr(null);
        }}
        onKeyDown={(e) => e.key === 'Enter' && save()}
        onFocus={(e) => e.currentTarget.select()}
        suffix="KG"
        error={err}
      />
      <div className="grid grid-cols-4 gap-2">
        {[-0.5, -0.1, 0.1, 0.5].map((d) => (
          <Button key={d} tone="ghost" onClick={() => bump(d)} className="whitespace-nowrap px-1! tracking-[0.05em]! tabular-nums">
            {d > 0 ? '+' : '−'}
            {Math.abs(d)}
          </Button>
        ))}
      </div>
      {n !== null && !err && (
        <p className={`text-center text-xs uppercase tracking-[0.2em] ${n > lastKg ? 'text-alert' : n < lastKg ? 'text-ok' : 'text-dim'}`}>
          vs último: {n > lastKg ? '+' : n < lastKg ? '−' : '±'}
          {Math.abs(n - lastKg).toFixed(1)} kg
        </p>
      )}
      <Button size="lg" onClick={save}>
        Registrar
      </Button>
    </div>
  );
}
