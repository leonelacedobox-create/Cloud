import { useEffect, useMemo, useState, type HTMLAttributes, type ReactNode } from 'react';

export type ChangeAnim = 'tick' | 'flash' | 'pop' | 'ring';
// clases enteras: Tailwind las detecta
const ANIM: Record<ChangeAnim, string> = { tick: 'animate-tick', flash: 'animate-flash', pop: 'animate-pop', ring: 'animate-ring' };

/** Cuántas veces cambió `value` desde que se montó (0 al montar). */
export function useChanged(value: unknown): number {
  const [s, set] = useState({ v: value, n: 0 });
  if (Object.is(s.v, value)) return s.n;
  // ajuste de estado durante el render (patrón de React para estado derivado de props)
  const next = { v: value, n: s.n + 1 };
  set(next);
  return next.n;
}

/**
 * Animación corta cuando el estado cambia, nunca al montar: cambiar de pestaña no hace bailar la pantalla.
 * La `key` nueva rearma el nodo y la animación corre una vez.
 */
export function Changed({ value, anim = 'tick', className = '', children }: { value: unknown; anim?: ChangeAnim; className?: string; children: ReactNode }) {
  const n = useChanged(value);
  return (
    <span key={n} className={`${n ? ANIM[anim] : ''} ${className}`} data-changed={n || undefined}>
      {children}
    </span>
  );
}

const seen = new Set<string>();

/**
 * true la primera vez en la sesión que aparece esta alerta (`key` = alerta + nivel): la interferencia de entrada
 * marca lo nuevo, no cada visita al HUD. Con `null` (sin alerta) devuelve false.
 */
export function useFreshAlert(key: string | null): boolean {
  const fresh = useMemo(() => key !== null && !seen.has(key), [key]);
  useEffect(() => {
    if (key !== null) seen.add(key);
  }, [key]);
  return fresh;
}

/** Contenedor de alerta que entra con interferencia la primera vez que aparece (`fresh` = alerta + nivel). */
export function FreshAlert({ fresh, as: Tag = 'section', ...rest }: { fresh: string; as?: 'section' | 'p' | 'div' } & HTMLAttributes<HTMLElement> & { 'data-keep-color'?: boolean }) {
  const isNew = useFreshAlert(fresh);
  return <Tag {...rest} data-fresh-alert={isNew || undefined} />;
}
