import { useMemo } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { BUCKET_LABEL, MIN_PAIRS, sleepPerf, sleepVerdict, strengthOf, type BucketStat } from '@/core/body/sleepPerf';
import { useStore } from '@/core/storage/persisted';
import { STRENGTH_MIN_EQ } from '@/core/strength/strength';
import { dayKey } from '@/core/time/dates';
import { WORKOUT_MIN_MIN } from '@/core/training/workout';
import { daysStore, getDay } from '@/state/days';
import { activityOn } from '@/state/exercise';
import { runsStore } from '@/state/runs';
import { strengthStore } from '@/state/strength';
import { workoutsStore } from '@/state/workouts';
import { dec } from '@/core/format/number';

const SCALE_S = 30;
/** diferencias menores son ruido de GPS y terreno */
const DEAD_S = 3;

/** Cuánto te cambia el ritmo y la constancia según cómo dormiste. */
export function SleepPerfCard() {
  const today = dayKey();
  const runs = useStore(runsStore);
  const strength = useStore(strengthStore);
  const workouts = useStore(workoutsStore);
  const days = useStore(daysStore);
  const p = useMemo(
    () =>
      sleepPerf({
        runs,
        today,
        sleepOn: (d) => getDay(days, d).sleepH,
        trainedOn: (d) => {
          const a = activityOn(d, runs, strength, workouts);
          return a.km >= 1 || a.minutes >= 15 || a.strength.eq >= STRENGTH_MIN_EQ || a.workouts.trainMin >= WORKOUT_MIN_MIN;
        },
      }),
    [runs, strength, workouts, days, today],
  );
  const ready = p.pairs.length >= MIN_PAIRS;
  const accent = !ready ? 'line' : (p.edgeS ?? 0) >= 5 || (p.edgeTrainPts ?? 0) >= 15 ? 'active' : 'ok';
  return (
    <HudFrame label="Sueño vs rendimiento" accent={accent}>
      <p className={`text-xs font-bold uppercase leading-snug tracking-[0.08em] ${ready ? 'text-ink' : 'text-dim'}`} data-sleepperf={p.pairs.length}>
        {sleepVerdict(p)}
      </p>
      <table className="mt-3 w-full text-[0.625rem] uppercase tracking-[0.08em]">
        <caption className="sr-only">Por horas dormidas: ritmo contra tu media y días entrenados</caption>
        <thead className="text-dim">
          <tr>
            <th scope="col" className="pb-1 text-left font-normal">Noche</th>
            <th scope="col" className="whitespace-nowrap pb-1 pl-2 text-right font-normal">Ritmo / km</th>
            <th scope="col" className="pb-1 pl-2 text-right font-normal">Entrenó</th>
          </tr>
        </thead>
        <tbody>
          {p.buckets.map((b) => (
            <Row key={b.b} s={b} />
          ))}
        </tbody>
      </table>
      <p className="mt-2 text-[0.625rem] text-dim">
        {p.r !== null ? `Correlación horas ↔ ritmo: r = ${dec(p.r, 2)} (${strengthOf(p.r)}). ` : ''}
        Últimos 90 días · cada carrera de 2 km o más contra tu ritmo medio de los 28 días previos.
      </p>
    </HudFrame>
  );
}

function Row({ s }: { s: BucketStat }) {
  const g = s.gainS;
  const rate = s.nights ? Math.round((s.trained / s.nights) * 100) : null;
  return (
    <tr className="border-t border-line" data-bucket={s.b}>
      <th scope="row" className="py-1.5 text-left font-bold">
        {BUCKET_LABEL[s.b]}
        <span className="block font-normal text-dim">
          {s.nights} noche{s.nights === 1 ? '' : 's'} · {s.runs} carr.
        </span>
      </th>
      <td className="py-1.5 pl-2">
        <span className="flex items-center justify-end gap-1.5">
          <span className="relative hidden h-1.5 w-10 bg-line min-[360px]:block" aria-hidden>
            <span className="absolute inset-y-0 left-1/2 w-px bg-dim" />
            {g !== null && <span className={`absolute inset-y-0 ${g >= 0 ? 'left-1/2 bg-ok' : 'right-1/2 bg-alert'}`} style={{ width: `${(Math.min(SCALE_S, Math.abs(g)) / SCALE_S) * 50}%` }} />}
          </span>
          <b className={`whitespace-nowrap text-right tabular-nums ${g === null || Math.abs(g) < DEAD_S ? 'text-dim' : g > 0 ? 'text-ok' : 'text-alert'}`}>
            {g === null ? '—' : Math.abs(g) < DEAD_S ? '≈ igual' : `${Math.abs(g)} s ${g > 0 ? 'mejor' : 'peor'}`}
          </b>
        </span>
      </td>
      <td className={`py-1.5 pl-2 text-right font-bold tabular-nums ${rate === null ? 'text-dim' : rate >= 70 ? 'text-ok' : rate >= 50 ? 'text-active' : 'text-alert'}`}>{rate === null ? '—' : `${rate} %`}</td>
    </tr>
  );
}
