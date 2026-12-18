import { checkpointM, CHECKPOINTS, hotZoneM } from './config';
import { leftM, progressM, type EvacLive } from './engine';

const pct = (x: number) => `${(Math.min(1, Math.max(0, x)) * 100).toFixed(2)}%`;

/**
 * Horda (rojo) a la izquierda, helicóptero (ámbar) a la derecha y el operador (verde) entre los dos, a escala.
 * Extras (C2 0.0.105): los puntos de control que faltan (marcas ámbar), la zona caliente (tramo rojo antes del
 * helicóptero) y, sin radar, solo tu avance hacia el helicóptero (la horda no se dibuja).
 */
export function ChaseBar({ l }: { l: EvacLive }) {
  const radar = !l.cfg.noRadarMode;
  const gap = Math.max(0, l.gapM);
  const left = leftM(l);
  const goal = l.cfg.extractionDistanceKm * 1000;
  // con radar: de la horda al helicóptero; sin radar: de la largada al helicóptero
  const total = radar ? gap + left : goal;
  const base = radar ? gap - progressM(l) : 0;
  const at = (m: number) => (total > 0 ? (base + m) / total : 1);
  const op = radar ? (total > 0 ? gap / total : 1) : progressM(l) / goal;
  const cps = l.cfg.checkpoints ? CHECKPOINTS.map((_, i) => checkpointM(l.cfg, i)).filter((m, i) => i >= l.cps && m > progressM(l)) : [];
  const hot = l.cfg.hotExtraction ? at(goal - hotZoneM(l.cfg)) : null;
  return (
    <div className="mt-2 short:mt-1" aria-hidden data-evac-bar={op.toFixed(3)} data-evac-radar={radar ? 'on' : 'off'}>
      <div className="relative h-5 low:h-3">
        <div className="absolute inset-x-0 top-1/2 border-t-2 border-dashed border-active/50" />
        {hot !== null && hot < 1 && <div className="absolute inset-y-1 right-0 bg-alert/25" style={{ left: pct(hot) }} data-evac-hot />}
        {radar ? (
          <>
            <div className="absolute left-0 top-1/2 h-2 -translate-y-1/2 bg-alert/60" style={{ width: pct(op) }} />
            <span className="absolute inset-y-0 left-0 w-1.5 bg-alert" />
          </>
        ) : (
          <div className="absolute left-0 top-1/2 h-2 -translate-y-1/2 bg-ok/30" style={{ width: pct(op) }} />
        )}
        {cps.map((m) => (
          <span key={m} className="absolute inset-y-1 w-1 -translate-x-1/2 bg-active" style={{ left: pct(at(m)) }} data-evac-cp />
        ))}
        <span className="absolute inset-y-0 w-2 -translate-x-1/2 border border-void bg-ok" style={{ left: pct(op) }} />
        <span className="absolute inset-y-0 right-0 w-1.5 bg-active" />
      </div>
      <div className="relative mt-0.5 flex justify-between text-[0.5625rem] font-bold uppercase tracking-[0.2em] short:hidden">
        <span className={radar ? 'text-alert' : 'text-dim'}>{radar ? 'Horda' : 'Largada'}</span>
        {/* debajo del operador, sin pisar los rótulos de las puntas */}
        <span className="absolute -translate-x-1/2 text-ok" style={{ left: pct(Math.min(0.6, Math.max(0.26, op))) }}>
          Vos
        </span>
        <span className="text-active">Helicóptero</span>
      </div>
    </div>
  );
}
