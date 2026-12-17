import { APP_NAME } from '@/config/app';
import { VersionTag } from './VersionTag';

/** Franja superior del HUD: identificador del sistema + versión. */
export function StatusBar() {
  return (
    <header className="flex h-10 shrink-0 items-center justify-between border-b border-line px-4">
      <div className="flex items-center gap-2 text-[11px] font-semibold uppercase tracking-[0.25em]">
        <span className="size-1.5 animate-blink bg-ok" aria-hidden />
        <span>{APP_NAME}</span>
      </div>
      <VersionTag />
    </header>
  );
}
