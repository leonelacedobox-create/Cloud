import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { KV } from '@/components/ui/KV';
import { Sheet } from '@/components/ui/Sheet';
import { bmi, bmiCategory, dailyBudget } from '@/core/mission/metabolism';
import { updateProfile } from '@/state/profile';
import type { MissionView } from '@/state/mission';
import { BioFields, emptyBioDraft, parseBio } from './BioFields';

const TONE = { ok: 'text-ok', active: 'text-active', alert: 'text-alert' } as const;

/** IMC, TMB, mantenimiento y límite diario estricto. */
export function MetabolismPanel({ m }: { m: MissionView }) {
  const [open, setOpen] = useState(false);
  const bio = m.profile.bio;

  return (
    <HudFrame label="Metabolismo" accent={bio ? 'active' : 'alert'}>
      {bio ? <Data m={m} /> : <p className="mb-3 text-xs uppercase tracking-[0.15em] text-alert">Biometría incompleta. Sin esto no hay límite calórico.</p>}
      <Button tone={bio ? 'ghost' : 'active'} className="mt-3" onClick={() => setOpen(true)}>
        {bio ? 'Editar biometría' : 'Completar biometría'}
      </Button>
      <Sheet open={open} onClose={() => setOpen(false)} title="Biometría">
        {open && <BioEditor initial={bio} onDone={() => setOpen(false)} />}
      </Sheet>
    </HudFrame>
  );
}

function Data({ m }: { m: MissionView }) {
  const bio = m.profile.bio!;
  const b = dailyBudget(m.currentKg, bio, m.plan.dailyDeficitKcal);
  const cat = bmiCategory(b.bmi);
  const targetBmi = bmi(m.profile.targetWeight, bio.heightCm);
  const kmDay = b.exerciseShortfall / (m.currentKg * 1.036);

  return (
    <>
      <div className="mb-3 flex items-end justify-between border-b border-line pb-3">
        <div>
          <p className="text-[9px] uppercase tracking-[0.25em] text-dim">Límite diario estricto</p>
          <p className="text-4xl font-bold tabular-nums text-active">
            {Math.round(b.dailyLimit)}
            <span className="ml-1 text-sm text-dim">KCAL</span>
          </p>
        </div>
        <div className="text-right">
          <p className="text-[9px] uppercase tracking-[0.25em] text-dim">IMC</p>
          <p className={`text-2xl font-bold tabular-nums ${TONE[cat.tone]}`}>{b.bmi.toFixed(1)}</p>
          <p className={`text-[9px] uppercase tracking-[0.15em] ${TONE[cat.tone]}`}>{cat.label}</p>
        </div>
      </div>
      <dl>
        <KV k="TMB (reposo)" v={`${Math.round(b.bmr)} KCAL`} />
        <KV k="Mantenimiento" v={`${Math.round(b.tdee)} KCAL`} />
        <KV k="Déficit exigido" v={`−${Number.isFinite(m.plan.dailyDeficitKcal) ? Math.round(m.plan.dailyDeficitKcal) : '∞'} KCAL`} tone="text-alert" />
        <KV k="IMC objetivo" v={targetBmi.toFixed(1)} tone={targetBmi < 18.5 ? 'text-alert' : 'text-ok'} />
      </dl>
      {b.exerciseShortfall > 0 && (
        <p className="mt-3 border border-alert p-2 text-[11px] font-semibold uppercase leading-relaxed tracking-[0.08em] text-alert">
          Piso de {b.floor} kcal alcanzado. Faltan {Math.round(b.exerciseShortfall)} kcal/día que solo salen corriendo: ≈{' '}
          {kmDay.toFixed(1)} km diarios obligatorios.
        </p>
      )}
      {targetBmi < 18.5 && (
        <p className="mt-2 text-[11px] uppercase tracking-[0.08em] text-alert">Objetivo bajo IMC 18.5. Revisalo.</p>
      )}
    </>
  );
}

function BioEditor({ initial, onDone }: { initial: MissionView['profile']['bio']; onDone: () => void }) {
  const [d, setD] = useState(emptyBioDraft(initial));
  const [err, setErr] = useState<string | null>(null);
  return (
    <div className="flex flex-col gap-4">
      <BioFields value={d} onChange={(v) => (setD(v), setErr(null))} error={err} />
      <Button
        size="lg"
        onClick={() => {
          const r = parseBio(d);
          if (!r.bio) return setErr(r.error);
          updateProfile({ bio: r.bio });
          onDone();
        }}
      >
        Guardar
      </Button>
    </div>
  );
}
