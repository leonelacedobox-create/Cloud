import { HudFrame } from '@/components/hud/HudFrame';
import { KV } from '@/components/ui/KV';
import { SEVERITY_TEXT, SEVERITY_TONE, minRealisticDays, type DeficitPlan } from '@/core/mission/deficit';
import { dec, int } from '@/core/format/number';

const TONE_TEXT = { ok: 'text-ok', active: 'text-active', alert: 'text-alert' } as const;

interface Props {
  plan: DeficitPlan;
  currentKg: number;
  targetKg: number;
  compact?: boolean;
}

/** Plan de déficit: kg/semana, kcal/día y clasificación de riesgo. */
export function PlanPanel({ plan, currentKg, targetKg, compact = false }: Props) {
  const tone = SEVERITY_TONE[plan.severity];
  const fin = Number.isFinite;
  const content = (
    <>
      <dl>
        <KV k="A eliminar" v={`${dec(plan.kgToLose)} KG`} />
        <KV k="Días restantes" v={plan.daysLeft} />
        <KV k="Ritmo exigido" v={fin(plan.kgPerWeek) ? `${dec(plan.kgPerWeek, 2)} KG/SEM` : '∞'} tone={TONE_TEXT[tone]} />
        <KV k="% corporal/sem" v={fin(plan.pctPerWeek) ? `${dec(plan.pctPerWeek, 2)} %` : '∞'} tone={TONE_TEXT[tone]} />
        <KV
          k="Déficit diario"
          v={fin(plan.dailyDeficitKcal) ? `${int(plan.dailyDeficitKcal)} KCAL` : '∞'}
          tone={TONE_TEXT[tone]}
        />
        <KV k="Clasificación" v={plan.severity.toUpperCase()} tone={TONE_TEXT[tone]} />
      </dl>
      <p className={`mt-3 text-xs uppercase leading-relaxed tracking-[0.1em] ${TONE_TEXT[tone]}`}>
        {SEVERITY_TEXT[plan.severity]}
      </p>
      {plan.severity === 'irreal' && plan.kgToLose > 0 && (
        <p className="mt-2 border border-alert p-2 text-[0.6875rem] uppercase tracking-[0.1em] text-alert">
          Mínimo realista: {minRealisticDays(currentKg, targetKg)} días.
        </p>
      )}
    </>
  );
  if (compact) return content;
  return (
    <HudFrame label="Plan de déficit" accent={tone}>
      {content}
    </HudFrame>
  );
}
