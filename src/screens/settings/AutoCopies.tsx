import { useEffect, useState } from 'react';
import { AUTO_KEEP, AUTO_WEEKS } from '@/core/backup/auto';
import { useReadable } from '@/core/store/store';
import { daysBetween, dayKey, fmtDay } from '@/core/time/dates';
import { autoCopies, autoSnapshot, vaultAvailable, vaultTick, type AutoCopy } from '@/state/backup';
import { ImportSheet } from './ImportSheet';

const hhmm = (iso: string) => new Date(iso).toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hour12: false });
const ago = (day: string) => {
  const n = daysBetween(day, dayKey());
  return n <= 0 ? 'hoy' : n === 1 ? 'ayer' : `hace ${n} días`;
};

const TAG = 'mr-1 font-bold uppercase tracking-[0.12em]';

/**
 * Copias guardadas en el teléfono (diarias, semanales y de emergencia): abrir una = misma hoja que importar un archivo.
 * «Guardar copia ahora» pisa la de hoy con lo actual (antes de tocar algo delicado).
 */
export function AutoCopies() {
  const tick = useReadable(vaultTick);
  const [list, setList] = useState<AutoCopy[] | null>(null);
  const [vault, setVault] = useState<boolean | null>(null);
  const [open, setOpen] = useState<AutoCopy | null>(null);
  const [msg, setMsg] = useState<{ text: string; bad?: boolean } | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let alive = true;
    void vaultAvailable().then((v) => alive && setVault(v));
    void autoCopies().then((l) => alive && setList(l));
    return () => {
      alive = false;
    };
  }, [tick]);

  if (vault === null || list === null) return null;
  if (!vault) {
    return (
      <p className="mt-4 text-xs font-bold uppercase leading-relaxed tracking-[0.1em] text-alert" data-vault="off">
        ✕ Sin bóveda local en este navegador: no hay copias automáticas. El .json exportado es tu única red.
      </p>
    );
  }

  const latest = list.find((c) => c.kind === 'auto');
  const saveNow = async () => {
    setBusy(true);
    const k = await autoSnapshot(dayKey(), { force: true });
    setBusy(false);
    setMsg(k ? { text: `✔ Copia de hoy guardada · ${hhmm(new Date().toISOString())}` } : { text: 'No se pudo guardar: terminá la carrera en curso o liberá espacio.', bad: true });
  };

  return (
    <div className="mt-4">
      <p className="hud-label">Copias automáticas · en este teléfono</p>
      <p className="mt-1 text-[0.625rem] uppercase tracking-[0.12em] text-dim" data-latest>
        {latest ? (
          <>
            Última: <span className="text-ink">{fmtDay(latest.day)} · {hhmm(latest.at)}</span>
          </>
        ) : (
          'Todavía no hay: la primera se guarda al abrir la app'
        )}
      </p>
      <button
        type="button"
        disabled={busy}
        onClick={saveNow}
        className="mt-2 min-h-11 w-full border border-line px-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] text-ink disabled:opacity-50"
      >
        {busy ? 'Guardando…' : 'Guardar copia ahora'}
      </button>
      <div role="status">{msg && <p className={`mt-1 text-[0.625rem] font-bold uppercase tracking-[0.15em] ${msg.bad ? 'text-alert' : 'text-ok'}`}>{msg.text}</p>}</div>
      {list.length > 0 && (
        <ul className="mt-1" aria-label="Copias automáticas">
          {list.map((c) => (
            <li key={c.key} className="flex items-center justify-between gap-3 border-b border-line py-1.5 last:border-b-0" data-copy={c.kind}>
              <div className="min-w-0">
                <p className="text-xs tabular-nums text-ink">
                  {c.kind === 'sos' && <span className={`${TAG} text-active`}>Emergencia</span>}
                  {c.weekly && <span className={`${TAG} text-dim`}>Semanal</span>}
                  {c.damaged && <span className={`${TAG} text-alert`}>✕ Dañada</span>}
                  {fmtDay(c.day)} <span className="text-dim">· {c.kind === 'sos' ? hhmm(c.at) : ago(c.day)}</span>
                </p>
                <p className="text-[0.625rem] uppercase tracking-[0.12em] text-dim">
                  {c.counts.weights} pesajes · {c.counts.runs} carreras · {c.counts.days} días
                </p>
              </div>
              <button type="button" onClick={() => setOpen(c)} className="min-h-11 shrink-0 border border-line px-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] text-ink">
                Ver
              </button>
            </li>
          ))}
        </ul>
      )}
      <p className="mt-2 text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
        Una por día: quedan las de los últimos {AUTO_KEEP} días y la última de cada semana durante {AUTO_WEEKS} semanas. Las de emergencia
        (almacenamiento lleno), las últimas 3. Sirven si rompés algo; si perdés el teléfono se pierden con él.
      </p>
      {open && <ImportSheet ins={open.inspection} title="Restaurar copia" onClose={() => setOpen(null)} />}
    </div>
  );
}
