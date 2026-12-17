import type { NoticeTone } from '@/core/notify/queue';
import { useReadable } from '@/core/store/store';
import { dismiss, noticesStore } from '@/state/notify';

const EDGE: Record<NoticeTone, string> = { ok: 'border-l-ok', alert: 'border-l-alert', active: 'border-l-active', water: 'border-l-water' };
const TITLE: Record<NoticeTone, string> = { ok: 'text-ok', alert: 'text-alert', active: 'text-active', water: 'text-water-lite' };
const BAR: Record<NoticeTone, string> = { ok: 'bg-ok', alert: 'bg-alert', active: 'bg-active', water: 'bg-water' };
const ICON: Record<NoticeTone, string> = { ok: '✔', alert: '⚠', active: '■', water: '●' };

/** Pila de avisos arriba, debajo de la barra de estado. Tocar para cerrar. */
export function Toaster() {
  const list = useReadable(noticesStore);
  return (
    <div className="pointer-events-none fixed inset-x-0 top-0 z-[55] flex flex-col items-stretch gap-2 px-3 pt-safe" aria-live="polite">
      <div className="h-11 shrink-0" aria-hidden />
      {list.map((n) => (
        // La región anunciada (status/alert) es el aviso; el botón para cerrarlo la cubre entera y tiene nombre propio.
        <div
          key={n.id}
          role={n.tone === 'alert' ? 'alert' : 'status'}
          className={`pointer-events-auto relative w-full overflow-hidden border border-line border-l-4 bg-panel/95 px-3 py-2.5 text-left shadow-[0_8px_24px_rgba(0,0,0,0.6)] backdrop-blur animate-toast ${EDGE[n.tone]}`}
        >
          <span className={`block text-[0.6875rem] font-black uppercase tracking-[0.15em] ${TITLE[n.tone]}`}>
            {ICON[n.tone]} {n.title}
          </span>
          {n.body && <span className="mt-0.5 block text-[0.625rem] uppercase tracking-[0.1em] text-dim">{n.body}</span>}
          {n.ms > 0 && (
            <span className={`absolute bottom-0 left-0 h-0.5 animate-drain ${BAR[n.tone]}`} style={{ animationDuration: `${n.ms}ms` }} aria-hidden />
          )}
          <button type="button" onClick={() => dismiss(n.id)} aria-label={`Cerrar aviso: ${n.title}`} className="absolute inset-0 cursor-pointer" />
        </div>
      ))}
    </div>
  );
}
