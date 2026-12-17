import { HudFrame } from '@/components/hud/HudFrame';
import { Changed } from '@/components/ui/Changed';
import { checklist, waterGoalMl } from '@/core/discipline/checklist';
import { useStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import { daysStore, getDay, setCheck, setSleep } from '@/state/days';
import { useDiscipline } from '@/state/ledger';
import { weightAt } from '@/state/weights';
import { int } from '@/core/format/number';

function Step({ onClick, children, label }: { onClick: () => void; children: string; label: string }) {
  return (
    <button type="button" onClick={onClick} aria-label={label} className="flex size-11 items-center justify-center border border-line text-base text-dim active:bg-void">
      {children}
    </button>
  );
}

/** Checklist militar del día: agua, entrenamiento, déficit, sueño. */
export function ChecklistCard() {
  const d = useDiscipline();
  const days = useStore(daysStore);
  if (!d) return null;
  const today = dayKey();
  const log = getDay(days, today);
  const kg = weightAt(d.src.weights, today, d.src.profile.startWeight);
  const t = d.todayVerdict;
  const items = checklist({ waterMl: log.waterMl, waterGoalMl: waterGoalMl(kg), trained: t.trained, deficitOk: t.deficitOk, sleepH: log.sleepH });
  const done = items.filter((i) => i.done).length;
  const ranByGps = t.kmRun >= 1 || t.burned > 0;

  return (
    <HudFrame label={`Checklist diario · ${done}/4`} accent={done === 4 ? 'ok' : done >= 2 ? 'active' : 'alert'}>
      <ul>
        {items.map((it) => (
          <li key={it.id} className="flex min-h-14 items-center gap-3 border-b border-line py-2 last:border-b-0">
            <Changed value={it.done} anim="pop" className={`flex size-7 shrink-0 items-center justify-center border text-xs font-bold transition-colors ${it.done ? 'border-ok bg-ok text-void' : 'border-alert text-alert'}`}>
              {it.done ? '✔' : '✘'}
            </Changed>
            <span className="min-w-0 flex-1">
              <span className="block text-xs font-bold uppercase tracking-[0.15em]">{it.label}</span>
              <span className={`block text-[0.625rem] uppercase tracking-[0.12em] ${it.done ? 'text-ok' : 'text-dim'}`}>{it.detail}</span>
            </span>
            {it.id === 'sleep' && (
              <span className="flex gap-1">
                <Step label="Restar media hora" onClick={() => setSleep(Math.max(0, (log.sleepH ?? 7) - 0.5))}>
                  −
                </Step>
                <Step label="Sumar media hora" onClick={() => setSleep((log.sleepH ?? 6.5) + 0.5)}>
                  +
                </Step>
              </span>
            )}
            {it.id === 'train' && !ranByGps && (log.steps ?? 0) > 0 && (
              <span className="text-[0.625rem] font-bold tabular-nums text-dim" data-check-steps>
                {int(log.steps ?? 0)} pasos
              </span>
            )}
            {it.id === 'train' && !ranByGps && !log.steps && (
              <button
                type="button"
                onClick={() => setCheck('steps', !log.checks.steps)}
                aria-pressed={!!log.checks.steps}
                className={`h-11 border px-2 text-[0.5625rem] font-bold uppercase tracking-[0.1em] ${log.checks.steps ? 'border-ok text-ok' : 'border-line text-dim'}`}
              >
                10k pasos
              </button>
            )}
          </li>
        ))}
      </ul>
      {done === 4 && <p className="mt-3 text-center text-xs font-black uppercase tracking-[0.3em] text-ok">Día limpio</p>}
    </HudFrame>
  );
}
