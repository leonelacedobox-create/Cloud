import { HudFrame } from '@/components/hud/HudFrame';
import { computeDebt, DEBT_INTEREST } from '@/core/discipline/debt';
import { dailyBudget } from '@/core/mission/metabolism';
import { computePlan } from '@/core/mission/deficit';
import { dayKey, fmtDay } from '@/core/time/dates';
import { activityOn } from '@/state/exercise';
import { missionStartDay, useDiscipline } from '@/state/ledger';
import { weightAt } from '@/state/weights';

const KIND = { penalty: ['+', 'text-alert', 'Castigo'], payment: ['−', 'text-ok', 'Pagado'], interest: ['+', 'text-alert', 'Interés'] } as const;

/** KM de deuda: lo que te pasaste o faltaste, convertido en kilómetros a pagar. */
export function DebtCard() {
  const d = useDiscipline();
  if (!d) return null;
  const today = dayKey();
  const { profile, runs, weights } = d.src;
  const kg = weightAt(weights, today, profile.startWeight);
  const base = profile.bio
    ? dailyBudget(kg, profile.bio, computePlan(kg, profile.targetWeight, profile.deadline, today).dailyDeficitKcal).exerciseShortfall / (kg * 1.036)
    : 0;
  const debt = computeDebt(d.ledger, (day) => activityOn(day, runs).km, missionStartDay(profile), today, base);
  const recent = debt.events.slice(-5).reverse();
  const owed = debt.debtKm > 0;

  return (
    <HudFrame label="KM de deuda" accent={owed ? 'alert' : 'ok'}>
      <div className="flex items-end justify-between">
        <p className={`text-6xl font-black leading-none tabular-nums ${owed ? 'text-alert' : 'text-ok'}`}>
          {debt.debtKm.toFixed(1)}
          <span className="ml-1 text-sm text-dim">KM</span>
        </p>
        <p className="text-right text-[10px] uppercase tracking-[0.15em] text-dim">
          {owed ? (
            <>
              Vence {fmtDay(debt.dueDay).slice(0, 5)}
              <br />
              <span className="text-alert">Impaga: +{DEBT_INTEREST * 100}%</span>
            </>
          ) : (
            'Sin deuda'
          )}
        </p>
      </div>
      {debt.overdueWeeks > 0 && owed && (
        <p className="mt-3 animate-blink text-[11px] font-black uppercase tracking-[0.2em] text-alert">Moroso · {debt.overdueWeeks} semana(s) vencida(s)</p>
      )}
      {base > 0.05 && <p className="mt-2 text-[10px] uppercase tracking-[0.12em] text-dim">Solo pagan los km por encima de tus {base.toFixed(1)} km diarios obligatorios.</p>}
      {recent.length > 0 && (
        <ul className="mt-3 border-t border-line pt-2">
          {recent.map((e, i) => {
            const [sign, tone, label] = KIND[e.kind];
            return (
              <li key={`${e.day}-${e.kind}-${i}`} className="flex justify-between py-1 text-[11px] uppercase tracking-[0.1em]">
                <span className="text-dim">
                  {fmtDay(e.day).slice(0, 5)} · {label}
                </span>
                <span className={`font-bold tabular-nums ${tone}`}>
                  {sign}
                  {e.km.toFixed(1)} km
                </span>
              </li>
            );
          })}
        </ul>
      )}
    </HudFrame>
  );
}
