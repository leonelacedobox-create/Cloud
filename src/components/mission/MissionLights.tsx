import { waterGoalMl } from '@/core/discipline/checklist';
import { deficitLight, moveLight, waterLight, worstLight, type Light, type LightInfo } from '@/core/discipline/trafficLight';
import { useStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import { useNow } from '@/core/time/useNow';
import { daysStore, getDay } from '@/state/days';
import { useActivity } from '@/state/exercise';
import { useDiscipline } from '@/state/ledger';
import { weightAt, weightsStore } from '@/state/weights';

const DOT: Record<Light, string> = { green: 'bg-ok shadow-[0_0_10px] shadow-ok/60', amber: 'bg-active shadow-[0_0_10px] shadow-active/50', red: 'bg-alert shadow-[0_0_10px] shadow-alert/60' };
const TXT: Record<Light, string> = { green: 'text-ok', amber: 'text-active', red: 'text-alert' };
const WORD: Record<Light, string> = { green: 'verde', amber: 'ámbar', red: 'rojo' };
const BORDER: Record<Light, string> = { green: 'border-ok/50', amber: 'border-active/50', red: 'border-alert' };

function Cell({ name, i }: { name: string; i: LightInfo }) {
  return (
    <li className="flex min-w-0 flex-col items-center gap-1 px-1 text-center" aria-label={`${name}: ${WORD[i.light]}. ${i.value}. ${i.hint}`}>
      <span aria-hidden className={`size-4 rounded-full ${DOT[i.light]}`} />
      <span className="mt-1 text-[0.625rem] font-bold uppercase tracking-[0.18em] text-ink">{name}</span>
      <span className={`text-xs font-bold tabular-nums ${TXT[i.light]}`}>{i.value}</span>
      <span className="text-[0.5625rem] uppercase leading-tight tracking-[0.08em] text-dim">{i.hint}</span>
    </li>
  );
}

/** Semáforo diario: déficit, movimiento y agua de un vistazo. */
export function MissionLights({ fallbackKg }: { fallbackKg: number }) {
  const now = useNow(60_000);
  const today = dayKey(now);
  const d = useDiscipline(today);
  const act = useActivity(today);
  const days = useStore(daysStore);
  const weights = useStore(weightsStore);
  if (!d) return null;
  const t = d.todayVerdict;
  const log = getDay(days, today);
  const def = deficitLight(t.eaten, log.food.length, t.status === 'void' ? null : t.limit + t.burned);
  const move = moveLight(t.trained, act.km, act.minutes, now);
  const water = waterLight(log.waterMl, waterGoalMl(weightAt(weights, today, fallbackKg)), now);
  const worst = worstLight([def.light, move.light, water.light]);
  return (
    <section aria-label="Semáforo de misión de hoy" className={`border bg-panel py-3 ${BORDER[worst]}`}>
      <ul className="grid grid-cols-3 divide-x divide-line">
        <Cell name="Déficit" i={def} />
        <Cell name="Movimiento" i={move} />
        <Cell name="Agua" i={water} />
      </ul>
    </section>
  );
}
