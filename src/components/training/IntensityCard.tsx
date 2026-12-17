import { HudFrame } from '@/components/hud/HudFrame';
import { useStore } from '@/core/storage/persisted';
import { INTENSITIES, INTENSITY, intensityWarning, suggestIntensity, type Intensity } from '@/core/training/intensity';
import { PLAN_LABEL } from '@/core/training/weekPlan';
import { dayKey } from '@/core/time/dates';
import { daysStore, getDay, intensityOf, setIntensity } from '@/state/days';
import { useLoadStatus } from '@/state/load';
import { usePlanView } from '@/state/plan';
import { settingsStore } from '@/state/settings';
import { useMission } from '@/state/mission';
import { useRecoveryView } from '@/state/recovery';
import { usePainZones } from '@/state/pains';
import { RecoveryPanel, RecoveryStart } from './RecoveryPanel';

const ON: Record<Intensity, string> = {
  soft: 'border-active bg-active text-void',
  standard: 'border-ok bg-ok text-void',
  assault: 'border-alert bg-alert text-void',
};
const ACCENT = { soft: 'active', standard: 'ok', assault: 'alert' } as const;

/** Intensidad del día: Suave, Estándar o Asalto. Escala el plan de hoy y las series de fuerza. */
export function IntensityCard() {
  const today = dayKey();
  const days = useStore(daysStore);
  const cur = intensityOf(days, today);
  const load = useLoadStatus(today);
  const worst = usePainZones(today)[0];
  const ctx = { level: load.level, noRest: load.noRest, sleepH: getDay(days, today).sleepH, pain: worst ? { level: worst.level, name: worst.name } : null };
  const sug = suggestIntensity(ctx);
  const warn = intensityWarning(cur, ctx);
  const row = usePlanView(today)?.rows.find((r) => r.p.day === today);
  const setPlan = useStore(settingsStore).setPlan;
  const d = INTENSITY[cur].setDelta;
  const sets = setPlan.pushups.sets;
  const rec = useRecoveryView(today);
  const kg = useMission()?.currentKg ?? 80;
  if (rec.active)
    return (
      <HudFrame label="Intensidad de hoy" accent={rec.credited ? 'ok' : 'active'}>
        <RecoveryPanel v={rec} kg={kg} />
      </HudFrame>
    );
  return (
    <HudFrame label="Intensidad de hoy" accent={warn ? 'alert' : ACCENT[cur]}>
      <div className="grid grid-fit-20 gap-1" role="radiogroup" aria-label="Intensidad del día" data-intensity={cur}>
        {INTENSITIES.map((i) => (
          <button
            key={i}
            type="button"
            role="radio"
            aria-checked={cur === i}
            onClick={() => setIntensity(i, today)}
            className={`relative h-12 border text-xs font-bold uppercase tracking-[0.1em] ${cur === i ? ON[i] : 'border-line text-dim'}`}
          >
            {INTENSITY[i].label}
            {sug.i === i && (
              <>
                <span className={`absolute right-1 top-0.5 text-[0.5625rem] ${cur === i ? 'text-void' : 'text-active'}`} aria-hidden>
                  ★
                </span>
                <span className="sr-only"> (sugerida)</span>
              </>
            )}
          </button>
        ))}
      </div>
      <p className="mt-2 text-xs text-dim">{INTENSITY[cur].desc}</p>
      <p className={`mt-1 text-[0.625rem] font-bold uppercase tracking-[0.1em] ${sug.i === cur ? 'text-dim' : 'text-active'}`} data-intensity-sug={sug.i}>
        ★ Sugerida: {INTENSITY[sug.i].label}. {sug.why}
      </p>
      <ul className="mt-2 flex flex-col gap-0.5 border-t border-line pt-2 text-[0.625rem] uppercase tracking-[0.1em] text-dim" data-intensity-effect>
        {row && (
          <li>
            Plan de hoy: <b className="text-ink">{PLAN_LABEL[row.p.kind]}</b>
            {row.p.km !== undefined && (
              <>
                {' '}
                {row.km !== row.p.km ? (
                  <>
                    <s>{row.p.km} km</s> → <b className="text-ink tabular-nums">{row.km} km</b>
                  </>
                ) : (
                  <b className="text-ink tabular-nums">{row.p.km} km</b>
                )}
              </>
            )}
          </li>
        )}
        <li>
          Series de fuerza: <b className="text-ink tabular-nums">{d ? `${sets} → ${Math.max(1, sets + d)}` : sets}</b> por ejercicio
        </li>
      </ul>
      {warn && (
        <p className="mt-2 border-l-4 border-alert pl-2 text-[0.6875rem] font-bold uppercase tracking-[0.08em] text-alert" role="alert">
          {warn}
        </p>
      )}
      <RecoveryStart v={rec} />
    </HudFrame>
  );
}
