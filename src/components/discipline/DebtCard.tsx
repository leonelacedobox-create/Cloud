import { HudFrame } from '@/components/hud/HudFrame';
import { DEBT_INTEREST } from '@/core/discipline/debt';
import { dayKey, fmtDay } from '@/core/time/dates';
import { debtOf } from '@/state/debt';
import { useDiscipline } from '@/state/ledger';
import { Tick } from '@/components/ui/Tick';
import { dec, pct } from '@/core/format/number';

const KIND = {
  penalty: ['+', 'text-alert', 'Castigo'],
  payment: ['−', 'text-ok', 'Pagado'],
  interest: ['+', 'text-alert', 'Interés'],
  evac: ['+', 'text-alert', 'Baja en combate'],
} as const;

/** KM de deuda: lo que te pasaste o faltaste, convertido en kilómetros a pagar. */
export function DebtCard() {
  const d = useDiscipline();
  if (!d) return null;
  const today = dayKey();
  const debt = debtOf(d, today);
  const base = debt.baseKm;
  const recent = debt.events.slice(-5).reverse();
  const owed = debt.debtKm > 0;

  return (
    <HudFrame label="KM de deuda" accent={owed ? 'alert' : 'ok'}>
      <div className="flex flex-wrap items-end justify-between gap-x-3 gap-y-2">
        <p className={`text-6xl font-black leading-none tabular-nums ${owed ? 'text-alert' : 'text-ok'}`}>
          <Tick value={debt.debtKm} format={(v) => dec(v)} unit={0.1} />
          <span className="ml-1 text-sm text-dim">KM</span>
        </p>
        <p className="ml-auto text-right text-xs uppercase tracking-[0.15em] text-dim">
          {owed ? (
            <>
              Vence {fmtDay(debt.dueDay).slice(0, 5)}
              <br />
              <span className="text-alert">Impaga: +{pct(DEBT_INTEREST * 100)}</span>
            </>
          ) : (
            'Sin deuda'
          )}
        </p>
      </div>
      {debt.overdueWeeks > 0 && owed && (
        <p className="mt-3 animate-blink text-[0.6875rem] font-black uppercase tracking-[0.2em] text-alert">Moroso · {debt.overdueWeeks} semana(s) vencida(s)</p>
      )}
      {base > 0.05 && <p className="mt-2 text-xs uppercase tracking-[0.12em] text-dim">Solo pagan los km por encima de tus {dec(base)} km diarios obligatorios.</p>}
      {recent.length > 0 && (
        <ul className="mt-3 border-t border-line pt-2">
          {recent.map((e, i) => {
            const [sign, tone, label] = KIND[e.kind];
            return (
              <li key={`${e.day}-${e.kind}-${i}`} className="flex justify-between py-1 text-[0.6875rem] uppercase tracking-[0.1em]">
                <span className="text-dim">
                  {fmtDay(e.day).slice(0, 5)} · {label}
                </span>
                <span className={`font-bold tabular-nums ${tone}`}>
                  {sign}
                  {dec(e.km)} km
                </span>
              </li>
            );
          })}
        </ul>
      )}
    </HudFrame>
  );
}
