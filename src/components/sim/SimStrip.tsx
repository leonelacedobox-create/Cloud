import { readSimFlag } from '@/state/simFlag';
import { setTab } from '@/state/ui';

// la marca solo cambia con una recarga (entrar y salir recargan): se lee una vez
const flag = readSimFlag();

/** Franja fija mientras se simula: nadie confunde los datos de prueba con su campaña. */
export function SimStrip({ onboarding = false }: { onboarding?: boolean }) {
  if (!flag) return null;
  const go = () => {
    setTab('settings');
    setTimeout(() => document.getElementById('sim-panel')?.scrollIntoView({ block: 'start' }), 200);
  };
  return (
    <section
      aria-label="Modo simulación"
      data-sim-strip
      data-keep-color
      className="flex w-full shrink-0 items-center gap-2 border-b border-active bg-[repeating-linear-gradient(135deg,rgb(255_184_0/0.18)_0_8px,transparent_8px_16px)] px-3 py-1 text-[0.6875rem] font-bold uppercase tracking-[0.12em] text-active"
    >
      <span aria-hidden>◆</span>
      <span className="min-w-0 flex-1">
        Simulación <span className="text-ink">· datos de prueba</span>
      </span>
      {!onboarding && (
        <button type="button" onClick={go} className="min-h-11 shrink-0 border border-active px-2 text-[0.625rem] uppercase tracking-[0.18em] text-active">
          Salir ›
        </button>
      )}
    </section>
  );
}
