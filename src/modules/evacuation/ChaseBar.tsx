import { leftM, type EvacLive } from './engine';

/** Horda (rojo) a la izquierda, helicóptero (ámbar) a la derecha y el operador (verde) entre los dos, a escala. */
export function ChaseBar({ l }: { l: EvacLive }) {
  const gap = Math.max(0, l.gapM);
  const total = gap + leftM(l);
  const op = total > 0 ? gap / total : 1;
  const at = `${(op * 100).toFixed(2)}%`;
  return (
    <div className="mt-2 short:mt-1" aria-hidden data-evac-bar={op.toFixed(3)}>
      <div className="relative h-5 low:h-3">
        <div className="absolute inset-x-0 top-1/2 border-t-2 border-dashed border-active/50" />
        <div className="absolute left-0 top-1/2 h-2 -translate-y-1/2 bg-alert/60" style={{ width: at }} />
        <span className="absolute inset-y-0 left-0 w-1.5 bg-alert" />
        <span className="absolute inset-y-0 w-2 -translate-x-1/2 border border-void bg-ok" style={{ left: at }} />
        <span className="absolute inset-y-0 right-0 w-1.5 bg-active" />
      </div>
      <div className="relative mt-0.5 flex justify-between text-[0.5625rem] font-bold uppercase tracking-[0.2em] short:hidden">
        <span className="text-alert">Horda</span>
        {/* debajo del operador, sin pisar los rótulos de las puntas */}
        <span className="absolute -translate-x-1/2 text-ok" style={{ left: `${(Math.min(0.6, Math.max(0.26, op)) * 100).toFixed(2)}%` }}>
          Vos
        </span>
        <span className="text-active">Helicóptero</span>
      </div>
    </div>
  );
}
