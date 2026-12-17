import { HudFrame } from '@/components/hud/HudFrame';
import { useStore } from '@/core/storage/persisted';
import { Segmented } from '@/components/ui/Segmented';
import { TEXT_SIZES, THEMES, UI_SCALES, type ThemeId, type UiScale } from '@/core/theme/themes';
import { nightWindow, VISION_MODES } from '@/core/theme/vision';
import { ACCENTS } from '@/core/theme/accents';
import { themeOf } from '@/core/theme/themes';
import { Toggle } from '@/components/ui/Toggle';
import { useReadable } from '@/core/store/store';
import { setSetting, settingsStore } from '@/state/settings';
import { scaleStore, visionStore } from '@/state/theme';
import { pct } from '@/core/format/number';

/** Colores de estado: iguales en todos los temas (se muestran para que se vea que no cambian). */
const STATE = ['var(--color-alert)', 'var(--color-ok)', 'var(--color-active)'];

const SCALES = UI_SCALES.map((v) => ({ value: String(v) as `${UiScale}`, label: pct(v) }));

/** Tema (marca + tinte de paneles) y escala de interfaz. Rojo, verde y ámbar conservan su significado siempre. */
export function ThemePanel() {
  const { theme, uiScale, vision, nightAuto, nightRed, bedAt, accent, textSize, motion } = useStore(settingsStore);
  const sysReduce = typeof window.matchMedia === 'function' && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  const live = useReadable(visionStore);
  const win = nightWindow(bedAt);
  const liveLabel = VISION_MODES.find((m) => m.value === live)?.label ?? live;
  // Escala efectiva: en pantallas angostas el agrandado se limita (sin contar la letra del sistema).
  const effective = Math.round(useReadable(scaleStore) * 100);
  const capped = effective < uiScale - 1;
  return (
    <HudFrame label="Apariencia" accent="line">
      <p className="mb-1 hud-label">Escala de interfaz</p>
      <Segmented full label="Escala de interfaz" value={String(uiScale) as `${UiScale}`} options={SCALES} onChange={(v) => setSetting('uiScale', Number(v) as UiScale)} />
      <p className="mb-3 mt-1 text-xs uppercase tracking-[0.12em] text-dim">
        Agranda texto y botones. Fuera de una carrera también podés pellizcar para hacer zoom.
        {capped && <span className="text-active"> En esta pantalla se aplica {pct(effective)} para que nada se corte.</span>}
      </p>
      <p className="mb-1 hud-label">Letra</p>
      <Segmented full label="Tamaño de letra" value={textSize} options={TEXT_SIZES} onChange={(v) => setSetting('textSize', v)} />
      <div className="mb-3 mt-2 border border-line bg-void p-2" data-text-preview={textSize}>
        <p className="text-[0.5625rem] uppercase tracking-[0.2em] text-dim">Rótulo chico · mínimo {TEXT_SIZES.find((t) => t.value === textSize)?.min} px</p>
        <p className="text-xs uppercase tracking-[0.12em] text-ink">Texto de detalle: así se leen las tarjetas.</p>
      </div>
      <Toggle
        label="Animaciones de estado"
        hint={sysReduce ? 'Tu sistema pide reducir movimiento: quedan apagadas igual.' : 'Un número que cambia, una alerta nueva, una meta cumplida. Cortas y una sola vez.'}
        on={motion && !sysReduce}
        onChange={(v) => setSetting('motion', v)}
      />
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
      <p className="mb-1 mt-4 hud-label">Acento</p>
      <div role="radiogroup" aria-label="Color de acento" className="grid grid-cols-3 gap-2" data-accent-picker={accent}>
        {ACCENTS.map((a) => {
          const on = a.id === accent;
          const hex = a.hex ?? themeOf(theme).brand;
          return (
            <button
              key={a.id}
              type="button"
              role="radio"
              aria-checked={on}
              onClick={() => setSetting('accent', a.id)}
              className={`flex min-h-14 min-w-0 flex-col items-center justify-center gap-1.5 border bg-void px-1 ${on ? 'border-brand' : 'border-line'}`}
            >
              <span className="size-4 shrink-0" style={{ background: hex, outline: a.hex ? undefined : '1px dashed var(--color-dim)', outlineOffset: 2 }} aria-hidden />
              <span className={`whitespace-nowrap text-[0.625rem] font-bold uppercase leading-tight tracking-[0.06em] ${on ? 'text-ink' : 'text-dim'}`}>{a.label}</span>
            </button>
          );
        })}
      </div>
      <p className="mt-1 text-xs uppercase tracking-[0.12em] text-dim">El acento pisa la marca del tema: navegación, botones, selectores y foco.</p>
      <p className="mb-1 mt-4 hud-label">Visión</p>
      <div role="radiogroup" aria-label="Modo de visión" className="grid grid-fit-24 gap-2" data-vision-picker>
        {VISION_MODES.map((m) => {
          const on = m.value === vision;
          return (
            <button
              key={m.value}
              type="button"
              role="radio"
              aria-checked={on}
              onClick={() => setSetting('vision', m.value)}
              className={`min-h-16 min-w-0 border p-2 text-left ${on ? 'border-brand' : 'border-line'} ${m.value === 'normal' ? 'bg-panel' : 'bg-void'}`}
            >
              <span className={`block text-[0.6875rem] font-bold uppercase tracking-[0.15em] ${on ? 'text-brand' : 'text-ink'}`}>
                {m.value === 'solar' ? '☀ ' : m.value === 'night' ? '☾ ' : ''}
                {m.label}
              </span>
              <span className="block text-[0.5625rem] uppercase tracking-[0.12em] text-dim">{m.hint}</span>
            </button>
          );
        })}
      </div>
      <p className="mt-1 text-xs uppercase tracking-[0.12em] text-dim">Solar: blanco puro y letra chica más grande (atajo «☀ Sol» en Correr). Nocturno: todo más oscuro, texto legible.</p>
      <div className="mt-2">
        <Toggle label="Nocturno automático" hint={`De ${win.from} a ${win.to} (1 h antes de acostarte, ${bedAt})`} on={nightAuto} onChange={(v) => setSetting('nightAuto', v)} />
        <Toggle label="Rojo total" hint="Visión nocturna: todo en rojo, sin luz verde ni azul. Leé los textos: los colores pierden significado." on={nightRed} onChange={(v) => setSetting('nightRed', v)} />
      </div>
      <p className="mt-1 text-[0.625rem] font-bold uppercase tracking-[0.15em] text-active" data-vision-live={live}>
        Ahora: {liveLabel}
        {live === 'night' && vision === 'normal' ? ' (automático)' : ''}
        {live === 'night' && nightRed ? ' · rojo total' : ''}
      </p>
      <p className="mt-3 text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
        Cambia la marca y los paneles. Rojo = déficit, verde = meta y ámbar = métrica activa no cambian nunca.
      </p>
    </HudFrame>
  );
}
