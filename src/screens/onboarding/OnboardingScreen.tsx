import { useState } from 'react';
import { APP_NAME } from '@/config/app';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { ImportAction } from '@/screens/settings/ImportAction';
import { enterSim } from '@/state/sim';
import { SIM_DAYS } from '@/core/sim/generate';
import { Field } from '@/components/ui/Field';
import { BioFields, emptyBioDraft, parseBio } from '@/components/mission/BioFields';
import { PlanPanel } from '@/components/mission/PlanPanel';
import { computePlan } from '@/core/mission/deficit';
import { parseDecimal } from '@/core/format/number';
import { minDeadline, validateDeadline, validateTarget, validateWeight } from '@/core/mission/validate';
import { dayKey, fmtDay } from '@/core/time/dates';
import { saveProfile } from '@/state/profile';
import { logWeight } from '@/state/weights';

type Step = 0 | 1 | 2 | 3 | 4;

const STEPS = ['Peso actual', 'Peso objetivo', 'Fecha límite', 'Biometría', 'Confirmación'] as const;
const LAST = 4;

/** Configuración inicial en 4 pasos. Sin vueltas. */
export function OnboardingScreen() {
  const today = dayKey();
  const [step, setStep] = useState<Step>(0);
  const [cur, setCur] = useState('');
  const [tgt, setTgt] = useState('');
  const [deadline, setDeadline] = useState('');
  const [touched, setTouched] = useState(false);
  const [bioDraft, setBioDraft] = useState(emptyBioDraft());
  const bioParsed = parseBio(bioDraft);

  const curN = parseDecimal(cur);
  const tgtN = parseDecimal(tgt);
  const errors = [
    validateWeight(curN),
    curN === null ? 'Falta el peso actual.' : validateTarget(curN, tgtN),
    validateDeadline(deadline, today),
    bioParsed.error,
    null,
  ] as const;
  const err = touched ? errors[step] : null;
  const plan =
    curN !== null && tgtN !== null && !errors[0] && !errors[1] && !errors[2]
      ? computePlan(curN, tgtN, deadline, today)
      : null;

  const next = () => {
    if (errors[step]) {
      setTouched(true);
      return;
    }
    setTouched(false);
    if (step < LAST) setStep((step + 1) as Step);
  };

  const commit = () => {
    const now = new Date().toISOString();
    logWeight(curN!, today);
    saveProfile({ startWeight: curN!, targetWeight: tgtN!, startDate: now, deadline, createdAt: now, bio: bioParsed.bio! });
  };

  return (
    <div className="flex min-h-full flex-col gap-6 p-4">
      <header className="pt-4">
        <p className="text-xs uppercase tracking-[0.22em] text-alert">// {APP_NAME} · alta de operador</p>
        <h1 className="mt-3 text-2xl font-bold uppercase leading-tight tracking-[0.1em]">
          Definí la misión.
          <br />
          <span className="text-dim">Sin mentirte.</span>
        </h1>
        <ol className="mt-5 grid grid-cols-5 gap-1" aria-label="Progreso">
          {STEPS.map((s, i) => (
            <li key={s} className={`h-1 ${i <= step ? 'bg-active' : 'bg-line'}`} title={s} />
          ))}
        </ol>
      </header>

      <HudFrame label={`Paso ${step + 1}/${STEPS.length} · ${STEPS[step]}`} accent={err ? 'alert' : 'active'}>
        {step === 0 && (
          <Field
            label="¿Cuánto pesás HOY?"
            big
            inputMode="decimal"
            autoFocus
            placeholder="00.0"
            value={cur}
            onChange={(e) => setCur(e.target.value)}
            onKeyDown={(e) => e.key === 'Enter' && next()}
            suffix="KG"
            error={err}
          />
        )}
        {step === 1 && (
          <Field
            label="¿A cuánto vas a bajar?"
            big
            inputMode="decimal"
            autoFocus
            placeholder="00.0"
            value={tgt}
            onChange={(e) => setTgt(e.target.value)}
            onKeyDown={(e) => e.key === 'Enter' && next()}
            suffix="KG"
            error={err}
          />
        )}
        {step === 2 && (
          <Field
            label="¿Para cuándo? Fecha exacta"
            type="date"
            min={minDeadline(today)}
            value={deadline}
            onChange={(e) => setDeadline(e.target.value)}
            error={err}
          />
        )}
        {step === 2 && plan && (
          <div className="mt-4 border-t border-line pt-3">
            <PlanPanel plan={plan} currentKg={curN!} targetKg={tgtN!} compact />
          </div>
        )}
        {step === 3 && <BioFields value={bioDraft} onChange={setBioDraft} error={err} />}
        {step === 4 && curN !== null && tgtN !== null && (
          <div className="space-y-2 text-sm uppercase tracking-[0.15em]">
            <p>
              Hoy: <b className="text-ink">{curN.toFixed(1)} kg</b>
            </p>
            <p>
              Objetivo: <b className="text-ok">{tgtN.toFixed(1)} kg</b>
            </p>
            <p>
              Límite: <b className="text-active">{fmtDay(deadline)}</b>
            </p>
            <p className="pt-3 text-xs text-alert">
              A eliminar: {(curN - tgtN).toFixed(1)} kg. Cada día cuenta. Cada falla se registra.
            </p>
          </div>
        )}
        {step === 4 && plan && (
          <div className="mt-4 border-t border-line pt-3">
            <PlanPanel plan={plan} currentKg={curN!} targetKg={tgtN!} compact />
          </div>
        )}
      </HudFrame>

      {step === 0 && <ImportAction className="mt-3">Tengo un respaldo · restaurar</ImportAction>}
      {step === 0 && <SimStart />}

      <div className="mt-auto flex gap-3 pb-4">
        {step > 0 && (
          <Button tone="ghost" size="lg" className="w-1/3 shrink-0" onClick={() => setStep((step - 1) as Step)}>
            Atrás
          </Button>
        )}
        {step < LAST ? (
          <Button size="lg" className="flex-1" onClick={next}>
            Siguiente
          </Button>
        ) : (
          <Button tone="alert" size="lg" className="flex-1" onClick={commit}>
            {plan?.severity === 'irreal' ? 'Acepto igual (irreal)' : 'Acepto la misión'}
          </Button>
        )}
      </div>
    </div>
  );
}

/** Ver la app andando antes de comprometerse: campaña de prueba; al salir vuelve a esta pantalla. */
function SimStart() {
  const [err, setErr] = useState<string | null>(null);
  const go = async () => {
    setErr(null);
    const r = await enterSim();
    if (!r.ok) setErr(r.error);
  };
  return (
    <>
      <Button className="mt-3" tone="ghost" onClick={go}>
        Probar con datos de prueba · {SIM_DAYS} días
      </Button>
      <div role="status">{err && <p className="mt-2 text-xs font-bold uppercase tracking-[0.1em] text-alert">✕ {err}</p>}</div>
    </>
  );
}
