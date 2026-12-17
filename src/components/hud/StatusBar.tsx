import { APP_NAME } from '@/config/app';
import { InboxBell } from '@/components/notify/InboxBell';
import { UpdateBanner } from '@/components/pwa/UpdateBanner';
import { useOnline } from '@/core/device/useOnline';
import { VersionTag } from './VersionTag';

/** Franja superior del HUD: identificador del sistema, conectividad, bitácora y versión. */
export function StatusBar({ bell = false }: { bell?: boolean }) {
  const online = useOnline();
  return (
    <>
      <header className="flex h-10 shrink-0 items-center justify-between border-b border-line px-4">
        <div className="flex items-center gap-2 text-[0.6875rem] font-semibold uppercase tracking-[0.25em]">
          {/* fijo: un parpadeo eterno en todas las pantallas mantenía el teléfono dibujando sin parar */}
          <span className={`size-1.5 ${online ? 'bg-ok' : 'bg-alert'}`} aria-hidden />
          <span>{APP_NAME}</span>
          <span className="inactive-tag hidden border border-alert px-1 text-[0.5625rem] font-bold tracking-[0.2em] text-alert">Inactivo</span>
          {!online && (
            <span className="border border-alert px-1 text-[0.5625rem] font-bold tracking-[0.2em] text-alert" role="status">
              Offline
            </span>
          )}
        </div>
        <div className="flex items-center gap-2">
          {bell && <InboxBell />}
          <VersionTag />
        </div>
      </header>
      <UpdateBanner />
    </>
  );
}
