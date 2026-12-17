import { useState } from 'react';
import { IconBell } from '@/components/icons/Icons';
import { badgeText, unreadOf } from '@/core/notify/inbox';
import { useStore } from '@/core/storage/persisted';
import { eventsStore } from '@/state/events';
import { InboxSheet } from './InboxSheet';

/** Campana de la barra superior: rojo si hay alertas sin leer, ámbar si sólo hay novedades. */
export function InboxBell() {
  const { inbox } = useStore(eventsStore);
  const [open, setOpen] = useState(false);
  const u = unreadOf(inbox);
  const tone = u.count === 0 ? 'text-dim' : u.alert ? 'text-alert' : 'text-active';
  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        aria-label={u.count ? `Bitácora: ${u.count} sin leer` : 'Bitácora de eventos'}
        className={`relative -my-0.5 flex size-11 items-center justify-center ${tone}`}
      >
        <IconBell width={20} height={20} />
        {u.count > 0 && (
          <span
            key={u.count}
            className={`absolute right-0.5 top-0.5 flex h-4 min-w-4 animate-pop items-center justify-center px-0.5 text-[0.5625rem] font-black leading-none tabular-nums text-void ${u.alert ? 'bg-alert' : 'bg-active'}`}
          >
            {badgeText(u.count)}
          </span>
        )}
      </button>
      <InboxSheet open={open} onClose={() => setOpen(false)} />
    </>
  );
}
