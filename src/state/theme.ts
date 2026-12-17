import { themeOf, themeVars, type ThemeId, type UiScale } from '@/core/theme/themes';
import { settingsStore } from './settings';

/** Fija las variables del tema en :root (inline: ganan sobre @theme sin depender del orden del CSS). */
export function applyTheme(id: ThemeId, root: HTMLElement = document.documentElement) {
  for (const [k, v] of Object.entries(themeVars(themeOf(id)))) root.style.setProperty(k, v);
  root.dataset.theme = id;
}

/** Escala: % sobre la letra del navegador (respeta la que eligió el usuario en el sistema). */
export function applyScale(scale: UiScale, root: HTMLElement = document.documentElement) {
  root.style.fontSize = scale === 100 ? '' : `${scale}%`;
}

/** Aplica tema y escala guardados antes del primer render y sigue los cambios. */
export function startTheme() {
  let { theme, uiScale } = settingsStore.get();
  applyTheme(theme);
  applyScale(uiScale);
  settingsStore.subscribe(() => {
    const s = settingsStore.get();
    if (s.theme !== theme) applyTheme((theme = s.theme));
    if (s.uiScale !== uiScale) applyScale((uiScale = s.uiScale));
  });
}
