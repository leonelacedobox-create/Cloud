import { HudFrame } from '@/components/hud/HudFrame';
import { useStore } from '@/core/storage/persisted';
import { Segmented } from '@/components/ui/Segmented';
import { THEMES, UI_SCALES, type ThemeId, type UiScale } from '@/core/theme/themes';
import { setSetting, settingsStore } from '@/state/settings';

/** Colores de estado: iguales en todos los temas (se muestran para que se vea que no cambian). */
const STATE = ['var(--color-alert)', 'var(--color-ok)', 'var(--color-active)'];

const SCALES = UI_SCALES.map((v) => ({ value: String(v) as `${UiScale}`, label: `${v}%` }));

/** Tema (marca + tinte de paneles) y escala de interfaz. Rojo, verde y ámbar conservan su significado siempre. */
export function ThemePanel() {
  const { theme, uiScale } = useStore(settingsStore);
  return (
    <HudFrame label="Apariencia" accent="line">
      <p className="mb-1 hud-label">Escala de interfaz</p>
      <Segmented full label="Escala de interfaz" value={String(uiScale) as `${UiScale}`} options={SCALES} onChange={(v) => setSetting('uiScale', Number(v) as UiScale)} />
      <p className="mb-3 mt-1 text-[0.625rem] uppercase tracking-[0.12em] text-dim">Agranda texto y botones. Fuera de una carrera también podés pellizcar para hacer zoom.</p>
      <p className="mb-1 hud-label">Tema</p>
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
              <span className="mt-2 block text-[0.6875rem] font-bold uppercase tracking-[0.15em]" style={{ color: on ? t.brand : 'var(--color-ink)' }}>
                {t.label}
              </span>
              <span className="block text-[0.5625rem] uppercase tracking-[0.15em] text-dim">{t.hint}</span>
              {on && (
                <span className="absolute right-2 top-7 text-xs font-bold" style={{ color: t.brand }} aria-hidden>
                  ✔
                </span>
              )}
            </button>
          );
        })}
      </div>
      <p className="mt-3 text-[0.625rem] uppercase leading-relaxed tracking-[0.12em] text-dim">
        Cambia la marca y los paneles. Rojo = déficit, verde = meta y ámbar = métrica activa no cambian nunca.
      </p>
    </HudFrame>
  );
}
