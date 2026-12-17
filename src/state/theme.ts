import { createStore } from '@/core/store/store';
import { themeOf, themeVars, type ThemeId, type UiScale } from '@/core/theme/themes';
import { settingsStore } from './settings';

/**
 * Escala efectiva (1 = 100 %). Puede ser menor que la elegida: en pantallas angostas el CSS limita el agrandado
 * (ver `html` en index.css) para que nada se corte. Los gráficos escalan con ésta, no con la del ajuste.
 */
export const scaleStore = createStore(1);

/** Fija las variables del tema en :root (inline: ganan sobre @theme sin depender del orden del CSS). */
export function applyTheme(id: ThemeId, root: HTMLElement = document.documentElement) {
  for (const [k, v] of Object.entries(themeVars(themeOf(id)))) root.style.setProperty(k, v);
  root.dataset.theme = id;
}

let probe: HTMLElement | null = null;

/** Letra raíz ÷ letra del sistema: lo que de verdad se agrandó. */
export function measureScale(root: HTMLElement = document.documentElement) {
  if (!probe) {
    probe = document.createElement('span');
    probe.setAttribute('aria-hidden', 'true');
    probe.style.cssText = 'position:absolute;visibility:hidden;pointer-events:none;font-size:medium';
    document.body.append(probe);
  }
  const base = parseFloat(getComputedStyle(probe).fontSize) || 16;
  const px = parseFloat(getComputedStyle(root).fontSize) || base;
  const k = Math.round((px / base) * 1000) / 1000;
  if (k !== scaleStore.get()) scaleStore.set(k);
}

/** Escala: % sobre la letra del navegador (respeta la que eligió el usuario en el sistema). */
export function applyScale(scale: UiScale, root: HTMLElement = document.documentElement) {
  root.style.setProperty('--ui-scale', `${scale}%`);
  measureScale(root);
}

/** Aplica tema y escala guardados antes del primer render y sigue los cambios. */
export function startTheme() {
  let { theme, uiScale } = settingsStore.get();
  applyTheme(theme);
  applyScale(uiScale);
  let raf = 0;
  window.addEventListener('resize', () => {
    cancelAnimationFrame(raf);
    raf = requestAnimationFrame(() => measureScale());
  });
  settingsStore.subscribe(() => {
    const s = settingsStore.get();
    if (s.theme !== theme) applyTheme((theme = s.theme));
    if (s.uiScale !== uiScale) applyScale((uiScale = s.uiScale));
  });
}
