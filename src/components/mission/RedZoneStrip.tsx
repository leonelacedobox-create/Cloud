import { useLayoutEffect } from 'react';
import { redZoneText } from '@/core/mission/redZone';
import { useMission, zoneOf } from '@/state/mission';

/**
 * Zona Roja: con el peso por encima de la curva ideal, franja fija bajo la barra de estado en todas las
 * pantallas y acentos críticos en toda la interfaz (html[data-zone]). No se cierra: se sale bajando.
 */
export function RedZoneStrip() {
  const m = useMission();
  const z = m ? zoneOf(m) : null;
  const level = z?.level ?? 'off';
  // antes del primer layout: --color-brand se hereda a todo el documento, y fijarlo después obligaba a
  // recalcular el estilo de toda la pantalla una segunda vez en pleno arranque
  useLayoutEffect(() => {
    const root = document.documentElement;
    if (level === 'off') delete root.dataset.zone;
    else root.dataset.zone = level;
    return () => {
      delete root.dataset.zone;
    };
  }, [level]);
  if (!z || z.level === 'off') return null;
  const t = redZoneText(z);
  return (
    <section aria-label={t.title} className="flex w-full shrink-0 items-center gap-2 border-b border-alert bg-alert/15 px-3 py-1.5 text-left text-[0.6875rem] font-bold uppercase tracking-[0.12em] text-alert">
      <span aria-hidden className="size-2 shrink-0 animate-blink bg-alert" />
      <span className="shrink-0">{t.title}</span>
      <span className="min-w-0 truncate font-semibold normal-case tracking-normal text-ink">+{z.kg.toFixed(2).replace('.', ',')} kg sobre la curva · ≈ {z.km.toFixed(1).replace('.', ',')} km</span>
      <span className="sr-only">. {t.body}</span>
    </section>
  );
}
