import { createElement, lazy, Suspense, useState, type ComponentType } from 'react';

/**
 * Pantalla diferida que no parpadea: si el módulo ya llegó (precarga), se dibuja directo; si no, suspende con
 * React.lazy. Cada instancia se queda con el camino con el que nació, así una carga tardía no la remonta.
 */
function screen<M, P extends object>(loader: () => Promise<M>, pick: (m: M) => ComponentType<P>) {
  let mod: M | undefined;
  const preload = () => loader().then((m) => (mod = m));
  const Lazy = lazy(() => preload().then((m) => ({ default: pick(m) })));
  function Screen(props: P) {
    const [ready] = useState(() => mod);
    return ready ? createElement(pick(ready), props) : createElement(Lazy, props);
  }
  return { Screen, preload };
}

/**
 * HUD y Correr van en el paquete principal (son el núcleo y una carrera no puede esperar red); Peso, Historial,
 * Ajustes y el alta se bajan aparte. El service worker los precachea igual, así que offline también abren.
 */
const weight = screen(() => import('./weight/WeightScreen'), (m) => m.WeightScreen);
const history = screen(() => import('./history/HistoryScreen'), (m) => m.HistoryScreen);
const settings = screen(() => import('./settings/SettingsScreen'), (m) => m.SettingsScreen);
const onboarding = screen(() => import('./onboarding/OnboardingScreen'), (m) => m.OnboardingScreen);

export const WeightScreen = weight.Screen;
export const HistoryScreen = history.Screen;
export const SettingsScreen = settings.Screen;
export const OnboardingScreen = onboarding.Screen;

/**
 * Hojas de entrenamiento (HIIT, descanso activo, consola de fuerza): sólo se dibujan al abrirlas, así que viajan
 * aparte del paquete principal. Cerradas no montan nada (ni siquiera piden el módulo).
 */
const hiit = screen(() => import('@/components/training/HiitSheet'), (m) => m.HiitSheet);
const rest = screen(() => import('@/components/training/ActiveRestSheet'), (m) => m.ActiveRestSheet);
const strength = screen(() => import('@/components/strength/StrengthSheet'), (m) => m.StrengthSheet);
type SheetProps = { open: boolean; onClose: () => void; kg: number };
const sheet = (S: ComponentType<SheetProps>) =>
  function DeferredSheet(p: SheetProps) {
    return p.open ? (
      <Suspense fallback={null}>
        <S {...p} />
      </Suspense>
    ) : null;
  };
export const HiitSheet = sheet(hiit.Screen);
export const ActiveRestSheet = sheet(rest.Screen);
export const StrengthSheet = sheet(strength.Screen);

/** Precarga en reposo para que cambiar de pestaña no muestre el «Cargando…». */
export function preloadScreens() {
  const go = () => [weight, history, settings, hiit, rest, strength].forEach((s) => void s.preload().catch(() => undefined));
  if (typeof requestIdleCallback === 'function') requestIdleCallback(go, { timeout: 3000 });
  else setTimeout(go, 1500);
}

export function ScreenFallback() {
  return <p className="py-16 text-center text-xs uppercase tracking-[0.3em] text-dim">Cargando…</p>;
}
