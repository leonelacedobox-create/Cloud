import { HudFrame } from '@/components/hud/HudFrame';
import { InstallAction, useInstallMethod } from '@/components/pwa/InstallAction';
import { KV } from '@/components/ui/KV';

const SHORTCUTS = ['Correr', 'Registrar peso', '+250 ml de agua', 'Antojo'];

/** Estado de instalación + accesos directos del ícono. */
export function InstallPanel() {
  const method = useInstallMethod();
  const ok = method === 'installed';
  return (
    <HudFrame label="Instalación" accent={ok ? 'ok' : 'active'}>
      <dl className="mb-3">
        <KV k="Estado" v={ok ? 'INSTALADA' : 'EN EL NAVEGADOR'} tone={ok ? 'text-ok' : 'text-active'} />
      </dl>
      <InstallAction method={method} />
      <p className="mt-3 text-[0.625rem] uppercase leading-relaxed tracking-[0.12em] text-dim">
        Accesos directos (mantené presionado el ícono): {SHORTCUTS.join(' · ')}.
      </p>
    </HudFrame>
  );
}
