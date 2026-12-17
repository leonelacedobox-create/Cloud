import { unlockAudio } from '@/core/audio/beep';
import { useStore } from '@/core/storage/persisted';
import { buildTimeline } from '@/core/training/timeline';
import { minutesSince, WARM_VALID_MIN, WARMUPS, type WarmupId } from '@/core/training/warmup';
import { useNow } from '@/core/time/useNow';
import { routineStore, startRoutine } from '@/state/routine';
import { showRoutine } from '@/state/sheets';
import { workoutsStore } from '@/state/workouts';
import { int } from '@/core/format/number';

const IDS: readonly WarmupId[] = ['short', 'full'];

/** Antes de largar: calentar 3 o 5 min, o el aviso de que ya está caliente. */
export function WarmupPrompt({ kg }: { kg: number }) {
  const list = useStore(workoutsStore);
  const session = useStore(routineStore);
  useNow(30_000); // repinta: el «hace X min» y el vencimiento a los 30
  const since = minutesSince(list, 'warmup', Date.now(), WARM_VALID_MIN);

  if (session?.kind === 'warmup')
    return (
      <button type="button" onClick={showRoutine} className="min-h-12 border border-active bg-active/10 px-3 text-left text-xs font-bold uppercase tracking-[0.15em] text-active" data-warmup="running">
        ● Calentando · volver a la rutina
      </button>
    );

  if (since !== null)
    return (
      <p className="border-l-4 border-ok bg-panel p-3 text-xs font-bold uppercase tracking-[0.12em] text-ok" data-warmup="done">
        ✔ Calentado {since === 0 ? 'recién' : `hace ${since} min`}. Salí ya.
      </p>
    );

  const start = (id: WarmupId) => {
    unlockAudio();
    startRoutine({ kind: 'warmup', label: WARMUPS[id].label, steps: [...WARMUPS[id].steps], kg });
    showRoutine();
  };

  return (
    <section className="border border-line bg-panel p-3" data-warmup="none">
      <p className="text-[0.6875rem] font-bold uppercase tracking-[0.12em] text-active">Sin calentar. Unos minutos ahora te ahorran una lesión.</p>
      <div className="mt-2 grid grid-cols-2 gap-2">
        {IDS.map((id) => (
          <button key={id} type="button" disabled={!!session} onClick={() => start(id)} className="min-h-12 border border-active text-xs font-black uppercase tracking-[0.15em] text-active active:bg-active/15 disabled:opacity-30">
            {WARMUPS[id].label}
            <span className="sr-only"> ({int(buildTimeline(WARMUPS[id].steps).totalMs / 1000)} segundos, guiado)</span>
          </button>
        ))}
      </div>
    </section>
  );
}
