import { createStore } from '@/core/store/store';
import { themeOf, themeVars, type ThemeId, type UiScale } from '@/core/theme/themes';
import { effectiveVision, VISION_KEYS, visionVars, type VisionMode } from '@/core/theme/vision';
import { withAccent, type AccentId } from '@/core/theme/accents';
import { settingsStore } from './settings';

/**
 * Escala efectiva (1 = 100 %). Puede ser menor que la elegida: en pantallas angostas el CSS limita el agrandado
 * (ver `html` en index.css) para que nada se corte. Los gráficos escalan con ésta, no con la del ajuste.
 */
export const scaleStore = createStore(1);

/** Modo de visión que se ve ahora (el elegido o el nocturno automático). */
export const visionStore = createStore<VisionMode>('normal');

/**
 * Fija las variables del tema y del modo de visión en :root (inline: ganan sobre @theme sin depender del orden
 * del CSS). Al salir de un modo, lo que el tema no define vuelve a los valores del CSS.
 */
export function applyTheme(id: ThemeId, vision: VisionMode = 'normal', root: HTMLElement = document.documentElement, nightRed = false, accent: AccentId = 'theme') {
  const t = withAccent(themeOf(id), accent);
  const base = themeVars(t);
  for (const k of VISION_KEYS) if (!(k in base)) root.style.removeProperty(k);
  for (const [k, v] of Object.entries({ ...base, ...visionVars(vision, t) })) root.style.setProperty(k, v);
  root.dataset.theme = id;
  root.dataset.vision = vision;
  root.dataset.accent = accent;
  if (nightRed && vision === 'night') root.dataset.nightred = '';
  else delete root.dataset.nightred;
  if (visionStore.get() !== vision) visionStore.set(vision);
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
  // escala grande de verdad (no la pedida: la que se aplicó): el CSS pasa filas de 4 datos a 2×2
  root.toggleAttribute('data-big', k >= 1.15);
  if (k !== scaleStore.get()) scaleStore.set(k);
}

/** Escala: % sobre la letra del navegador (respeta la que eligió el usuario en el sistema). */
export function applyScale(scale: UiScale, root: HTMLElement = document.documentElement) {
  root.style.setProperty('--ui-scale', `${scale}%`);
  measureScale(root);
}

/** Aplica tema y escala guardados antes del primer render y sigue los cambios. */
export function startTheme() {
  let { uiScale } = settingsStore.get();
  let applied = '';
  // tema + modo efectivo (el nocturno automático depende de la hora: se revisa cada minuto)
  const sync = () => {
    const s = settingsStore.get();
    const v = effectiveVision(s.vision, s.nightAuto, new Date(), s.bedAt);
    document.documentElement.dataset.text = s.textSize;
    document.documentElement.dataset.motion = s.motion ? 'on' : 'off';
    const key = `${s.theme}|${v}|${s.nightRed}|${s.accent}`;
    if (key === applied) return;
    applied = key;
    applyTheme(s.theme, v, document.documentElement, s.nightRed, s.accent);
  };
  sync();
  setInterval(sync, 60_000);
  document.addEventListener('visibilitychange', () => document.visibilityState === 'visible' && sync());
  applyScale(uiScale);
  let raf = 0;
  window.addEventListener('resize', () => {
    cancelAnimationFrame(raf);
    raf = requestAnimationFrame(() => measureScale());
  });
  settingsStore.subscribe(() => {
    const s = settingsStore.get();
    sync();
    if (s.uiScale !== uiScale) applyScale((uiScale = s.uiScale));
  });
}
