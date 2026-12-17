import { HudFrame } from '@/components/hud/HudFrame';
import { useStore } from '@/core/storage/persisted';
import { THEMES, type ThemeId } from '@/core/theme/themes';
import { setSetting, settingsStore } from '@/state/settings';

/** Colores de estado: iguales en todos los temas (se muestran para que se vea que no cambian). */
const STATE = ['var(--color-alert)', 'var(--color-ok)', 'var(--color-active)'];

/** Selector de tema: marca + tinte de paneles. Rojo, verde y ámbar conservan su significado siempre. */
export function ThemePanel() {
  const { theme } = useStore(settingsStore);
  return (
    <HudFrame label="Tema" accent="line">
      <div role="radiogroup" aria-label="Tema visual" className="grid grid-cols-2 gap-2">
        {THEMES.map((t) => {
          const on = t.id === theme;
          return (
            <button
              key={t.id}
              type="button"
              role="radio"
              aria-checked={on}
              onClick={() => setSetting('theme', t.id as ThemeId)}
              className="relative min-h-20 border p-2.5 text-left"
              style={{ background: t.panel, borderColor: on ? t.brand : t.line }}
            >
              <span className="flex items-center gap-1.5" aria-hidden>
                <span className="size-4" style={{ background: t.brand }} />
                <span className="ml-auto flex gap-1">
                  {STATE.map((c) => (
                    <span key={c} className="size-1.5" style={{ background: c }} />
                  ))}
                </span>
              </span>
              <span className="mt-2 block text-[11px] font-bold uppercase tracking-[0.15em]" style={{ color: on ? t.brand : 'var(--color-ink)' }}>
                {t.label}
              </span>
              <span className="block text-[9px] uppercase tracking-[0.15em] text-dim">{t.hint}</span>
              {on && (
                <span className="absolute right-2 top-7 text-xs font-bold" style={{ color: t.brand }} aria-hidden>
                  ✔
                </span>
              )}
            </button>
          );
        })}
      </div>
      <p className="mt-3 text-[10px] uppercase leading-relaxed tracking-[0.12em] text-dim">
        Cambia la marca y los paneles. Rojo = déficit, verde = meta y ámbar = métrica activa no cambian nunca.
      </p>
    </HudFrame>
  );
}
