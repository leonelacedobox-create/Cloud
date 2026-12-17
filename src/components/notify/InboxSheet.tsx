import { useState } from 'react';
import { Sheet } from '@/components/ui/Sheet';
import { groupInbox } from '@/core/notify/inbox';
import type { NoticeTone } from '@/core/notify/queue';
import { useStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import { clearInbox, eventsStore, INBOX_MAX, markInboxRead } from '@/state/events';

const BAR: Record<NoticeTone, string> = { ok: 'border-l-ok', alert: 'border-l-alert', active: 'border-l-active', water: 'border-l-water-lite' };
const TXT: Record<NoticeTone, string> = { ok: 'text-ok', alert: 'text-alert', active: 'text-active', water: 'text-water-lite' };
const hhmm = (ts: number) => new Date(ts).toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hour12: false });

/** Bitácora de eventos: ascensos, rachas, veredictos, deudas, carreras. */
export function InboxSheet({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { inbox } = useStore(eventsStore);
  const [armed, setArmed] = useState(false);
  const groups = groupInbox(inbox, dayKey());
  const close = () => {
    markInboxRead();
    setArmed(false);
    onClose();
  };

  return (
    <Sheet open={open} title="Bitácora de eventos" onClose={close}>
      {groups.length === 0 ? (
        <p className="py-8 text-center text-[0.6875rem] uppercase leading-relaxed tracking-[0.15em] text-dim">
          Sin eventos.
          <br />
          Se registran ascensos, rachas, días fallados, deudas y carreras.
        </p>
      ) : (
        <div className="flex flex-col gap-4">
          {groups.map((g) => (
            <section key={g.day} aria-label={g.label}>
              <h3 className="hud-label mb-1.5">{g.label}</h3>
              <ul className="flex flex-col gap-1.5">
                {g.items.map((it, i) => (
                  <li key={`${it.ts}-${i}`} className={`border border-l-2 border-line bg-void px-3 py-2 ${BAR[it.tone]}`}>
                    <div className="flex items-baseline justify-between gap-2">
                      <p className={`text-xs font-bold uppercase tracking-[0.12em] ${TXT[it.tone]}`}>
                        {!it.read && <span className="mr-1.5 inline-block size-1.5 translate-y-[-1px] bg-ink align-middle" role="img" aria-label="Nuevo" />}
                        {it.title}
                      </p>
                      <span className="shrink-0 text-[0.625rem] tabular-nums text-dim">{hhmm(it.ts)}</span>
                    </div>
                    {it.body && <p className="mt-0.5 text-[0.6875rem] leading-snug text-dim">{it.body}</p>}
                  </li>
                ))}
              </ul>
            </section>
          ))}
          <div className="flex items-center justify-between gap-2 border-t border-line pt-3">
            <span className="text-[0.625rem] uppercase tracking-[0.12em] text-dim">
              {inbox.length}/{INBOX_MAX} guardados
            </span>
            <button
              type="button"
              onClick={() => (armed ? (clearInbox(), setArmed(false)) : setArmed(true))}
              className={`min-h-11 border px-3 text-[0.625rem] font-bold uppercase tracking-[0.15em] ${armed ? 'border-alert bg-alert text-void' : 'border-line text-dim'}`}
            >
              {armed ? 'Confirmar vaciado' : 'Vaciar'}
            </button>
          </div>
        </div>
      )}
    </Sheet>
  );
}
