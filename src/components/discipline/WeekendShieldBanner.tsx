import { SHIELD_CUT, SHIELD_PENALTY_X, shieldEve, shieldOn } from '@/core/discipline/weekendShield';
import { useStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import { settingsStore, shieldFromOf } from '@/state/settings';
import { pct } from '@/core/format/number';

/** Escudo de fin de semana: activo de viernes a domingo; el jueves avisa que arranca mañana. */
export function WeekendShieldBanner() {
  const st = useStore(settingsStore);
  const today = dayKey();
  const from = shieldFromOf(st);
  if (!from) return null;
  if (shieldOn(today, from)) {
    return (
      <section aria-label="Escudo de fin de semana activo" className="border border-active bg-active/10 p-3">
        <p className="flex items-center gap-2 text-xs font-black uppercase tracking-[0.2em] text-active">
          <span aria-hidden>⛨</span> Escudo de fin de semana · activo
        </p>
        <p className="mt-1 text-[0.6875rem] font-semibold uppercase leading-relaxed tracking-[0.06em] text-ink">
          Viernes a domingo: límite −{pct(SHIELD_CUT * 100)} y castigo ×{SHIELD_PENALTY_X}. «Es finde» no es una excusa.
        </p>
      </section>
    );
  }
  if (shieldEve(today)) {
    return (
      <p className="border border-line p-2 text-[0.6875rem] font-semibold uppercase tracking-[0.1em] text-dim">
        <span className="text-active">⛨ Mañana se activa el escudo.</span> Planificá la comida del finde hoy.
      </p>
    );
  }
  return null;
}
