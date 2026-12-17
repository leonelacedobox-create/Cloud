import { waterGoalMl } from '@/core/discipline/checklist';
import { disciplineIndex } from '@/core/discipline/disciplineIndex';
import { calorieDebt, usualPace } from '@/core/mission/calorieDebt';
import { mandatoryKm, noMercyOrders } from '@/core/mission/noMercy';
import { useStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import { daysStore, getDay } from '@/state/days';
import { debtOf } from '@/state/debt';
import { useActivity } from '@/state/exercise';
import { missionStartDay, useDiscipline } from '@/state/ledger';
import { zoneOf, type MissionView } from '@/state/mission';
import { runsStore } from '@/state/runs';
import { useWeighStatus } from '@/state/weighIn';
import { weightAt, weightsStore } from '@/state/weights';

const n1 = (v: number) => v.toFixed(1).replace('.', ',');
const n2 = (v: number) => v.toFixed(2).replace('.', ',');

function Cell({ k, v, tone = 'text-ink' }: { k: string; v: string; tone?: string }) {
  return (
    <div className="border-b border-line py-1.5">
      <dt className="text-[0.5625rem] uppercase tracking-[0.25em] text-dim">{k}</dt>
      <dd className={`text-xl font-black tabular-nums leading-tight ${tone}`}>{v}</dd>
    </div>
  );
}

/** Modo Sin piedad: números crudos y órdenes. Nada de frases. */
export function NoMercyHud({ m }: { m: MissionView }) {
  const today = dayKey();
  const d = useDiscipline(today);
  const act = useActivity(today);
  const days = useStore(daysStore);
  const weights = useStore(weightsStore);
  const runs = useStore(runsStore);
  const weigh = useWeighStatus();
  if (!d) return null;
  const t = d.todayVerdict;
  const log = getDay(days, today);
  const goal = waterGoalMl(weightAt(weights, today, m.currentKg));
  const available = t.status === 'void' ? null : t.limit + t.burned;
  const left = available === null ? null : Math.round(available - t.eaten);
  const debt = debtOf(d, today).debtKm;
  const z = zoneOf(m);
  const idx = disciplineIndex(d.ledger, today, missionStartDay(d.src.profile), t).total.pct;
  const orders = noMercyOrders({
    weighDue: weigh.state === 'due',
    weighedToday: m.weighedToday,
    kcalLeft: left,
    foodLogged: log.food.length > 0,
    overKm: left !== null && left < 0 ? calorieDebt(-left, m.currentKg, usualPace(runs)).km : 0,
    trained: t.trained,
    runKm: mandatoryKm(debt),
    waterLeftMl: Math.max(0, goal - log.waterMl),
    debtKm: debt,
    redKg: z.kg,
  });
  return (
    <section aria-label="Modo sin piedad" data-keep-color className="border-2 border-alert bg-void p-3">
      <p className="text-[0.625rem] font-black uppercase tracking-[0.3em] text-alert">// Sin piedad</p>
      <ol className="mt-2 flex flex-col gap-1">
        {orders.length ? (
          orders.map((o, i) => (
            <li key={o} className="flex gap-2 text-sm font-black uppercase tracking-[0.06em] text-ink">
              <span className="text-alert tabular-nums">{String(i + 1).padStart(2, '0')}</span>
              {o}
            </li>
          ))
        ) : (
          <li className="text-sm font-black uppercase text-ok">Cumplido. Mañana igual.</li>
        )}
      </ol>
      <dl className="mt-3 grid grid-cols-3 gap-x-3">
        <Cell k="Peso" v={n1(m.currentKg)} />
        <Cell k="Falta" v={n1(Math.max(0, m.currentKg - m.profile.targetWeight))} />
        <Cell k="Desvío" v={`${m.deviationKg > 0 ? '+' : ''}${n2(m.deviationKg)}`} tone={m.deviationKg > 0.1 ? 'text-alert' : 'text-ok'} />
        <Cell k="Kcal libres" v={left === null ? '—' : left < 0 ? `−${-left}` : String(left)} tone={left !== null && left < 0 ? 'text-alert' : 'text-ink'} />
        <Cell k="Km hoy" v={n1(act.km)} tone={t.trained ? 'text-ok' : 'text-alert'} />
        <Cell k="Agua L" v={`${n1(log.waterMl / 1000)}/${n1(goal / 1000)}`} tone={log.waterMl >= goal ? 'text-ok' : 'text-ink'} />
        <Cell k="Racha" v={String(d.streak.current)} tone={d.streak.current ? 'text-ok' : 'text-alert'} />
        <Cell k="ID" v={idx === null ? '—' : `${Math.round(idx)}%`} />
        <Cell k="Deuda km" v={n1(debt)} tone={debt > 0 ? 'text-alert' : 'text-ok'} />
        <Cell k="Días" v={String(m.plan.daysLeft)} />
        <Cell k="Kg/día" v={m.plan.daysLeft ? n2(m.plan.kgToLose / m.plan.daysLeft) : '—'} />
        <Cell k="Kcal déf." v={Number.isFinite(m.plan.dailyDeficitKcal) ? String(Math.round(m.plan.dailyDeficitKcal)) : '∞'} />
      </dl>
    </section>
  );
}
