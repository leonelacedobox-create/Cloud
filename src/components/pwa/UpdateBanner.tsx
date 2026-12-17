import { updateAllowed } from '@/core/pwa/update';
import { useReadable } from '@/core/store/store';
import { applyUpdate, pwaStore } from '@/state/pwa';
import { runStore } from '@/state/run';

/** Franja ámbar bajo la barra superior cuando hay una versión nueva instalada. */
export function UpdateBanner() {
  const { waiting, waitingVersion } = useReadable(pwaStore);
  const run = useReadable(runStore);
  if (!waiting) return null;
  const ok = updateAllowed(run.status);
  return (
    <div role="status" className="flex min-h-11 shrink-0 animate-toast items-center justify-between gap-3 border-b border-active bg-active/10 px-4 py-1.5">
      <p className="text-[0.625rem] font-bold uppercase leading-snug tracking-[0.15em] text-active">
        Actualización lista{waitingVersion ? ` · v${waitingVersion}` : ''}
        {!ok && <span className="block font-normal text-dim">Se aplica al terminar la carrera</span>}
      </p>
      <button
        type="button"
        disabled={!ok}
        onClick={applyUpdate}
        className="min-h-9 shrink-0 border border-active bg-active px-3 text-[0.625rem] font-black uppercase tracking-[0.15em] text-void disabled:border-line disabled:bg-transparent disabled:text-mute"
      >
        Aplicar
      </button>
    </div>
  );
}
