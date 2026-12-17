import { APP_VERSION } from '@/config/app';

/** Etiqueta discreta de versión. Va en una esquina del HUD en todas las pantallas. */
export function VersionTag() {
  return (
    <span className="text-[0.625rem] tracking-[0.15em] text-dim">
      <span className="sr-only">Versión </span>v{APP_VERSION}
    </span>
  );
}
