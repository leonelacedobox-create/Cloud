import { useState } from 'react';
import { Sheet } from '@/components/ui/Sheet';
import { Button } from '@/components/ui/Button';
import { unlockAudio } from '@/core/audio/beep';
import { useStore } from '@/core/storage/persisted';
import { ACTIVE_REST_MIN, ACTIVE_REST_PER_WEEK, ACTIVE_REST_RANGE, MOBILITY_STEPS, REST_ACTIVITIES, REST_ACTIVITY_IDS, restKcal, restQuota, type RestActivity } from '@/core/training/activeRest';
import { dayKey, fmtDay } from '@/core/time/dates';
import { notify } from '@/state/notify';
import { startRoutine } from '@/state/routine';
import { showRoutine } from '@/state/sheets';
import { logWorkout, workoutsStore } from '@/state/workouts';
import { int } from '@/core/format/number';

interface Props {
  open: boolean;
  onClose: () => void;
  kg: number;
}

/** Descanso activo: un día por semana, ≥ 20 min suaves, salva el día sin carrera. */
export function ActiveRestSheet({ open, onClose, kg }: Props) {
  return (
    <Sheet open={open} onClose={onClose} title="Descanso activo" tone="ok">
      {open && <Body kg={kg} onDone={onClose} />}
    </Sheet>
  );
}

function Body({ kg, onDone }: { kg: number; onDone: () => void }) {
  const list = useStore(workoutsStore);
  const [act, setAct] = useState<RestActivity>('walk');
  const [min, setMin] = useState(30);
  const today = dayKey();
  const q = restQuota(list, today);
  const todayCredited = q.creditedDay === today;
  const willCount = todayCredited || (q.left > 0 && min >= ACTIVE_REST_MIN);
  const kcal = restKcal(act, min, kg);
  const step = (d: 1 | -1) => setMin((m) => Math.max(ACTIVE_REST_RANGE.min, Math.min(ACTIVE_REST_RANGE.max, m + d * ACTIVE_REST_RANGE.step)));

  const save = () => {
    const w = logWorkout({ kind: 'activeRest', label: REST_ACTIVITIES[act].label, totalS: min * 60, workS: min * 60, kcal });
    if (w) notify({ tone: willCount ? 'ok' : 'active', log: true, title: `Descanso activo: ${w.label} ${min}′`, body: willCount ? `+${int(kcal)} kcal. Día salvado. Mañana se vuelve a correr.` : `+${int(kcal)} kcal. No salva el día: cupo semanal usado o menos de ${ACTIVE_REST_MIN} min.` });
    onDone();
  };
  const guided = () => {
    unlockAudio();
    startRoutine({ kind: 'activeRest', label: 'Movilidad 20', steps: MOBILITY_STEPS, kg });
    onDone();
    showRoutine();
  };

  return (
    <div className="flex flex-col gap-4" data-activerest>
      <p className={`border px-3 py-2 text-[0.6875rem] font-bold uppercase tracking-[0.12em] ${q.left > 0 || todayCredited ? 'border-ok text-ok' : 'border-alert text-alert'}`} data-rest-quota>
        {todayCredited
          ? '✔ Hoy ya es tu descanso activo de la semana.'
          : q.left > 0
            ? `Cupo de la semana: ${q.used}/${ACTIVE_REST_PER_WEEK}. ≥ ${ACTIVE_REST_MIN} min salva el día.`
            : `Cupo usado (${q.creditedDay ? fmtDay(q.creditedDay) : ''}). Esto suma kcal pero no salva el día.`}
      </p>
      <div className="grid grid-cols-3 gap-1.5" role="radiogroup" aria-label="Actividad">
        {REST_ACTIVITY_IDS.map((a) => (
          <button
            key={a}
            type="button"
            role="radio"
            aria-checked={a === act}
            onClick={() => setAct(a)}
            className={`min-h-12 border text-[0.625rem] font-bold uppercase tracking-[0.1em] ${a === act ? 'border-ok bg-ok text-void' : 'border-line text-dim'}`}
          >
            {REST_ACTIVITIES[a].label}
          </button>
        ))}
      </div>
      <div className="flex min-h-14 items-center gap-2 border-y border-line">
        <span className="flex-1 hud-caption">Minutos</span>
        <button type="button" aria-label="Menos minutos" onClick={() => step(-1)} className="h-11 w-11 border border-line text-lg font-bold">
          −
        </button>
        <output className="w-16 text-center text-2xl font-black tabular-nums" aria-label="Minutos">
          {min}
        </output>
        <button type="button" aria-label="Más minutos" onClick={() => step(1)} className="h-11 w-11 border border-line text-lg font-bold">
          +
        </button>
      </div>
      <p className="text-xs text-dim">
        ≈ <b className="text-ink tabular-nums">{int(kcal)}</b> kcal · {willCount ? <span className="font-bold text-ok">salva el día</span> : <span className="font-bold text-alert">no salva el día</span>}
      </p>
      <Button tone="ok" size="lg" onClick={save}>
        Registrar {REST_ACTIVITIES[act].label.toLowerCase()} {min}′
      </Button>
      <Button tone="ghost" onClick={guided}>
        Movilidad guiada · 20′
      </Button>
    </div>
  );
}
