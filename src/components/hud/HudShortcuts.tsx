import { useEffect, useState } from 'react';
import { useStore } from '@/core/storage/persisted';
import { foodCatalog, resolveHudActions, type HudAction, type HudTone } from '@/state/hudActions';
import { shortcutsStore } from '@/state/foods';
import { settingsStore } from '@/state/settings';

const BIG: Record<HudTone, string> = { water: 'text-water-lite', brand: 'text-brand', alert: 'text-alert', active: 'text-active' };
const ARMED_MS = 3000;

/** Fila de accesos rápidos bajo el mensaje del sistema (Ajustes → Accesos rápidos). */
export function HudShortcuts() {
  const { hud } = useStore(settingsStore);
  const mine = useStore(shortcutsStore);
  const actions = resolveHudActions(hud, foodCatalog(mine));
  const [armed, setArmed] = useState<string | null>(null);

  useEffect(() => {
    if (!armed) return;
    const t = setTimeout(() => setArmed(null), ARMED_MS);
    return () => clearTimeout(t);
  }, [armed]);

  if (actions.length === 0) return null;

  const tap = (a: HudAction) => {
    if (a.confirm && armed !== a.id) return setArmed(a.id);
    setArmed(null);
    a.run();
  };

  return (
    <nav aria-label="Accesos rápidos" className="grid gap-2" style={{ gridTemplateColumns: `repeat(${actions.length}, minmax(0, 1fr))` }}>
      {actions.map((a) => {
        const on = armed === a.id;
        return (
          <button
            key={a.id}
            type="button"
            onClick={() => tap(a)}
            aria-label={on ? `Confirmar ${a.big} ${a.label}` : `${a.big} ${a.label}`}
            className={`flex min-h-16 flex-col items-center justify-center border px-1 py-2 ${on ? 'border-active bg-active text-void' : 'border-line bg-panel'}`}
          >
            <span className={`text-lg font-black leading-none tabular-nums ${on ? '' : BIG[a.tone]}`}>{on ? '¿OK?' : a.big}</span>
            <span className={`mt-1 max-w-full truncate text-[0.5625rem] font-semibold uppercase tracking-[0.15em] ${on ? '' : 'text-dim'}`}>{on ? `${a.big} · tocá` : a.label}</span>
          </button>
        );
      })}
    </nav>
  );
}
