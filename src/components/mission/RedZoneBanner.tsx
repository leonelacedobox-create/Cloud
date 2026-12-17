import { FreshAlert } from '@/components/ui/Changed';
import { redZoneText } from '@/core/mission/redZone';
import type { MissionView } from '@/state/mission';
import { zoneOf } from '@/state/mission';

/** Cartel permanente del HUD en Zona Roja: no se oculta ni se mueve. */
export function RedZoneBanner({ m }: { m: MissionView }) {
  const z = zoneOf(m);
  if (z.level === 'off') return null;
  const t = redZoneText(z);
  const crit = z.level === 'critical';
  return (
    <FreshAlert fresh={`redzone:${z.level}`} data-keep-color role="alert" className={`border-2 border-alert p-3 ${crit ? 'bg-alert text-void' : 'bg-alert/10 text-alert'}`}>
      <p className="text-sm font-black uppercase tracking-[0.2em]">⚠ {t.title}</p>
      <p className={`mt-1 text-xs font-semibold uppercase leading-relaxed ${crit ? 'text-void' : 'text-ink'}`}>{t.body}</p>
    </FreshAlert>
  );
}
