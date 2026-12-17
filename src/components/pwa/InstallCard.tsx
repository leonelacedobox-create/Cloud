import { HudFrame } from '@/components/hud/HudFrame';
import { useStore } from '@/core/storage/persisted';
import { dismissInstall, uiStore } from '@/state/ui';
import { InstallAction, useInstallMethod } from './InstallAction';

/** Tarjeta del HUD (una vez): empuja a instalar. Se cierra para siempre con «Ahora no». */
export function InstallCard() {
  const method = useInstallMethod();
  const { installDismissed } = useStore(uiStore);
  if (method === 'installed' || installDismissed) return null;
  return (
    <HudFrame label="Instalá la app" accent="active">
      <p className="mb-3 text-[0.6875rem] uppercase leading-relaxed tracking-[0.1em] text-dim">
        Pantalla completa, abre sin red y el GPS no compite con otras pestañas. Una app en el navegador es una excusa más.
      </p>
      <InstallAction method={method} />
      <button type="button" onClick={dismissInstall} className="mt-2 min-h-11 w-full text-[0.625rem] font-bold uppercase tracking-[0.2em] text-mute">
        Ahora no
      </button>
    </HudFrame>
  );
}
