import { useTween } from '@/core/anim/useTween';

/** Número con conteo animado. `format` recibe el valor intermedio. `unit` = paso mínimo visible. */
export function Tick({ value, format, unit = 1 }: { value: number; format: (v: number) => string; unit?: number }) {
  const v = useTween(value, unit);
  return <>{format(v)}</>;
}
