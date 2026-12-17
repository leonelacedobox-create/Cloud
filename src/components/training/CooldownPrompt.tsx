import { unlockAudio } from '@/core/audio/beep';
import { useStore } from '@/core/storage/persisted';
import { COOLDOWN, minutesSince } from '@/core/training/warmup';
import { useNow } from '@/core/time/useNow';
import { routineStore, startRoutine } from '@/state/routine';
import { showRoutine } from '@/state/sheets';
import { workoutsStore } from '@/state/workouts';

/** Ventana para enfriar después de terminar: pasada la hora ya no tiene sentido ofrecerlo. */
export const COOL_WINDOW_MIN = 60;

export function startCooldown(kg: number) {
  unlockAudio();
  startRoutine({ kind: 'cooldown', label: COOLDOWN.label, steps: [...COOLDOWN.steps], kg });
  showRoutine();
}

/** Después de correr: enfriar 5 min guiado (trote suave + estiramientos), o la marca de que ya se hizo. */
export function CooldownPrompt({ kg, endedAt }: { kg: number; endedAt: number }) {
  const list = useStore(workoutsStore);
  const session = useStore(routineStore);
  useNow(30_000);
  const now = Date.now();
  const since = minutesSince(list, 'cooldown', now, COOL_WINDOW_MIN);
  const doneAfter = since !== null && now - since * 60_000 >= endedAt - 60_000;

  if (session?.kind === 'cooldown')
    return (
      <button type="button" onClick={showRoutine} className="min-h-12 border border-water-lite bg-water-lite/10 px-3 text-left text-xs font-bold uppercase tracking-[0.15em] text-water-lite" data-cooldown="running">
        ● Enfriando · volver a la rutina
      </button>
    );
  if (doneAfter)
    return (
      <p className="border-l-4 border-ok bg-panel p-3 text-xs font-bold uppercase tracking-[0.12em] text-ok" data-cooldown="done">
        ✔ Enfriado. Mañana las piernas te lo agradecen.
      </p>
    );
  if (now - endedAt > COOL_WINDOW_MIN * 60_000) return null;
  return (
    <section className="border border-line bg-panel p-3" data-cooldown="none">
      <p className="text-[0.6875rem] font-bold uppercase tracking-[0.12em] text-water-lite">Cortar en seco endurece. 5 minutos de enfriamiento.</p>
      <button type="button" disabled={!!session} onClick={() => startCooldown(kg)} className="mt-2 min-h-12 w-full border border-water-lite text-xs font-black uppercase tracking-[0.15em] text-water-lite active:bg-water-lite/15 disabled:opacity-30">
        {COOLDOWN.label} · guiado
      </button>
    </section>
  );
}
