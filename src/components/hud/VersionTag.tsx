import { APP_CAMPAIGN, APP_VERSION } from '@/config/app';

/** Etiqueta discreta de versión. Va en una esquina del HUD en todas las pantallas. Campaña + versión: «C2 · v0.0.1». */
export function VersionTag() {
  return (
    <span className="whitespace-nowrap text-[0.625rem] tracking-[0.15em] text-dim">
      <span className="sr-only">Campaña {APP_CAMPAIGN}, versión </span>
      <span aria-hidden>C{APP_CAMPAIGN} · </span>v{APP_VERSION}
    </span>
  );
}
