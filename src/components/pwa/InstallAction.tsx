import { Button } from '@/components/ui/Button';
import { isStandalone } from '@/core/device/displayMode';
import { installMethod, isIOS, type InstallMethod } from '@/core/pwa/install';
import { useReadable } from '@/core/store/store';
import { promptInstall, pwaStore } from '@/state/pwa';

export function useInstallMethod(): InstallMethod {
  const { installEvent, installed } = useReadable(pwaStore);
  const ios = typeof navigator !== 'undefined' && isIOS(navigator.userAgent, navigator.platform, navigator.maxTouchPoints);
  return installMethod({ standalone: installed || isStandalone(), hasPrompt: !!installEvent, ios });
}

/** Botón nativo (Android/Chrome) o pasos manuales (iOS / otros navegadores). */
export function InstallAction({ method }: { method: InstallMethod }) {
  if (method === 'installed') return null;
  if (method === 'prompt')
    return (
      <Button size="lg" onClick={() => void promptInstall()}>
        Instalar app
      </Button>
    );
  const steps =
    method === 'ios'
      ? ['Abrí esta página en Safari', 'Tocá Compartir (□↑)', '«Agregar a pantalla de inicio»']
      : ['Abrí el menú del navegador (⋮)', '«Instalar app» o «Agregar a pantalla de inicio»'];
  return (
    <ol className="flex flex-col gap-1.5">
      {steps.map((s, i) => (
        <li key={s} className="flex items-center gap-2.5 text-[0.6875rem] uppercase tracking-[0.1em] text-ink">
          <span className="flex size-6 shrink-0 items-center justify-center border border-active text-[0.625rem] font-bold text-active">{i + 1}</span>
          {s}
        </li>
      ))}
    </ol>
  );
}
