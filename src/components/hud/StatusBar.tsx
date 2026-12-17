import { APP_NAME } from '@/config/app';
import { InboxBell } from '@/components/notify/InboxBell';
import { VersionTag } from './VersionTag';

/** Franja superior del HUD: identificador del sistema, bitácora y versión. */
export function StatusBar({ bell = false }: { bell?: boolean }) {
  return (
    <header className="flex h-10 shrink-0 items-center justify-between border-b border-line px-4">
      <div className="flex items-center gap-2 text-[11px] font-semibold uppercase tracking-[0.25em]">
        <span className="size-1.5 animate-blink bg-ok" aria-hidden />
        <span>{APP_NAME}</span>
      </div>
      <div className="flex items-center gap-2">
        {bell && <InboxBell />}
        <VersionTag />
      </div>
    </header>
  );
}
