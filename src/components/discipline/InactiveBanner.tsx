import { Button } from '@/components/ui/Button';
import { FreshAlert } from '@/components/ui/Changed';
import type { Inactivity } from '@/core/discipline/inactivity';
import { setTab } from '@/state/ui';

/** OPERADOR INACTIVO (+48 h sin entrenar) o aviso previo desde las 36 h. Queda a color aunque el resto se apague. */
export function InactiveBanner({ i }: { i: Inactivity | null }) {
  if (!i || i.state === 'active') return null;
  if (i.state === 'idle') {
    return (
      <FreshAlert as="p" fresh="idle:warn" data-keep-color className="border border-active p-2 text-[0.6875rem] font-bold uppercase tracking-[0.1em] text-active">
        {i.hours} h sin entrenar. En {i.leftH} h pasás a inactivo.
      </FreshAlert>
    );
  }
  return (
    <FreshAlert fresh="idle:inactive" data-keep-color role="alert" className="border-2 border-alert bg-void p-4">
      <p className="flex items-center gap-2 text-lg font-black uppercase tracking-[0.25em] text-alert">
        <span aria-hidden className="size-2.5 animate-blink bg-alert" /> Operador inactivo
      </p>
      <p className="mt-1 text-xs font-semibold uppercase leading-relaxed tracking-[0.08em] text-ink">
        {i.hours} h sin carrera ni sesión de fuerza{i.lastTs ? '' : ' desde el alta'}. El sistema se apaga con vos. Movete y vuelve el color.
      </p>
      <Button className="mt-3" onClick={() => setTab('run')}>
        ▶ Correr ahora
      </Button>
    </FreshAlert>
  );
}
