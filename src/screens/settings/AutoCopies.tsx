import { useEffect, useState } from 'react';
import { daysBetween, dayKey, fmtDay } from '@/core/time/dates';
import { autoCopies, type AutoCopy } from '@/state/backup';
import { ImportSheet } from './ImportSheet';

const hhmm = (iso: string) => new Date(iso).toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hour12: false });
const ago = (day: string) => {
  const n = daysBetween(day, dayKey());
  return n <= 0 ? 'hoy' : n === 1 ? 'ayer' : `hace ${n} días`;
};

/** Copias guardadas en el teléfono (diarias y de emergencia): abrir una = misma hoja que importar un archivo. */
export function AutoCopies() {
  const [list, setList] = useState<AutoCopy[] | null>(null);
  const [open, setOpen] = useState<AutoCopy | null>(null);

  useEffect(() => {
    let alive = true;
    void autoCopies().then((l) => alive && setList(l));
    return () => {
      alive = false;
    };
  }, []);

  if (!list || list.length === 0) return null;

  return (
    <div className="mt-4">
      <p className="hud-label">Copias automáticas · en este teléfono</p>
      <ul className="mt-1" aria-label="Copias automáticas">
        {list.map((c) => (
          <li key={c.key} className="flex items-center justify-between gap-3 border-b border-line py-1.5 last:border-b-0">
            <div className="min-w-0">
              <p className="text-xs tabular-nums text-ink">
                {c.kind === 'sos' && <span className="mr-1 font-bold uppercase tracking-[0.12em] text-active">Emergencia</span>}
                {fmtDay(c.day)} <span className="text-dim">· {c.kind === 'sos' ? hhmm(c.at) : ago(c.day)}</span>
              </p>
              <p className="truncate text-[0.625rem] uppercase tracking-[0.12em] text-dim">
                {c.counts.weights} pesajes · {c.counts.runs} carreras · {c.counts.days} días
              </p>
            </div>
            <button type="button" onClick={() => setOpen(c)} className="min-h-11 shrink-0 border border-line px-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] text-ink">
              Ver
            </button>
          </li>
        ))}
      </ul>
      <p className="mt-2 text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
        Una por día, se guardan 3; las de emergencia (almacenamiento lleno), las últimas 3. Sirven si rompés algo; si
        perdés el teléfono se pierden con él.
      </p>
      {open && <ImportSheet ins={open.inspection} title="Restaurar copia" onClose={() => setOpen(null)} />}
    </div>
  );
}
