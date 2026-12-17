import { HudFrame } from '@/components/hud/HudFrame';
import { useStore } from '@/core/storage/persisted';
import { Segmented } from '@/components/ui/Segmented';
import { THEMES, UI_SCALES, type ThemeId, type UiScale } from '@/core/theme/themes';
import { VISION_MODES } from '@/core/theme/vision';
import { useReadable } from '@/core/store/store';
import { setSetting, settingsStore } from '@/state/settings';
import { scaleStore } from '@/state/theme';

/** Colores de estado: iguales en todos los temas (se muestran para que se vea que no cambian). */
const STATE = ['var(--color-alert)', 'var(--color-ok)', 'var(--color-active)'];

const SCALES = UI_SCALES.map((v) => ({ value: String(v) as `${UiScale}`, label: `${v}%` }));

/** Tema (marca + tinte de paneles) y escala de interfaz. Rojo, verde y ámbar conservan su significado siempre. */
export function ThemePanel() {
  const { theme, uiScale, vision } = useStore(settingsStore);
  // Escala efectiva: en pantallas angostas el agrandado se limita (sin contar la letra del sistema).
  const effective = Math.round(useReadable(scaleStore) * 100);
  const capped = effective < uiScale - 1;
  return (
    <HudFrame label="Apariencia" accent="line">
      <p className="mb-1 hud-label">Escala de interfaz</p>
      <Segmented full label="Escala de interfaz" value={String(uiScale) as `${UiScale}`} options={SCALES} onChange={(v) => setSetting('uiScale', Number(v) as UiScale)} />
      <p className="mb-3 mt-1 text-xs uppercase tracking-[0.12em] text-dim">
        Agranda texto y botones. Fuera de una carrera también podés pellizcar para hacer zoom.
        {capped && <span className="text-active"> En esta pantalla se aplica {effective}% para que nada se corte.</span>}
      </p>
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
      <p className="mb-1 mt-4 hud-label">Visión</p>
      <div role="radiogroup" aria-label="Modo de visión" className="grid grid-cols-2 gap-2" data-vision-picker>
        {VISION_MODES.map((m) => {
          const on = m.value === vision;
          return (
            <button
              key={m.value}
              type="button"
              role="radio"
              aria-checked={on}
              onClick={() => setSetting('vision', m.value)}
              className={`min-h-16 border p-2.5 text-left ${on ? 'border-brand' : 'border-line'} ${m.value === 'solar' ? 'bg-void' : 'bg-panel'}`}
            >
              <span className={`block text-[0.6875rem] font-bold uppercase tracking-[0.15em] ${on ? 'text-brand' : 'text-ink'}`}>
                {m.value === 'solar' ? '☀ ' : ''}
                {m.label}
              </span>
              <span className="block text-[0.5625rem] uppercase tracking-[0.12em] text-dim">{m.hint}</span>
            </button>
          );
        })}
      </div>
      <p className="mt-1 text-xs uppercase tracking-[0.12em] text-dim">Solar: blanco puro, grises claros, bordes marcados y letra chica más grande. Atajo «☀ Sol» en Correr.</p>
      <p className="mt-3 text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
        Cambia la marca y los paneles. Rojo = déficit, verde = meta y ámbar = métrica activa no cambian nunca.
      </p>
    </HudFrame>
  );
}
