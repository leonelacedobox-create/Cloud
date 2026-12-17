import { themeOf, themeVars, type ThemeId } from '@/core/theme/themes';
import { settingsStore } from './settings';

/** Fija las variables del tema en :root (inline: ganan sobre @theme sin depender del orden del CSS). */
export function applyTheme(id: ThemeId, root: HTMLElement = document.documentElement) {
  for (const [k, v] of Object.entries(themeVars(themeOf(id)))) root.style.setProperty(k, v);
  root.dataset.theme = id;
}

/** Aplica el tema guardado antes del primer render y sigue los cambios. */
export function startTheme() {
  let cur = settingsStore.get().theme;
  applyTheme(cur);
  settingsStore.subscribe(() => {
    const next = settingsStore.get().theme;
    if (next !== cur) applyTheme((cur = next));
  });
}
