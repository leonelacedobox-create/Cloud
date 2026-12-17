import { APP_VERSION } from '@/config/app';

/** Etiqueta discreta de versión. Va en una esquina del HUD en todas las pantallas. */
export function VersionTag() {
  return (
    <span className="text-[0.625rem] tracking-[0.15em] text-mute" aria-label={`Versión ${APP_VERSION}`}>
      v{APP_VERSION}
    </span>
  );
}
