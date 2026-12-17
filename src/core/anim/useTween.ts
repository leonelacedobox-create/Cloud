import { useEffect, useRef, useState } from 'react';
import { prefersReducedMotion } from '@/core/device/reducedMotion';
import { tweenAt, tweenMs } from './tween';

/**
 * Número que «cuenta» hasta su nuevo valor. Al montar muestra el valor final
 * (sin conteo desde cero); sólo anima los cambios. Respeta «reducir movimiento».
 */
export function useTween(target: number, unit = 1): number {
  const [v, setV] = useState(target);
  const cur = useRef(target);
  const raf = useRef(0);

  useEffect(() => {
    const from = cur.current;
    if (from === target || !Number.isFinite(from) || !Number.isFinite(target) || prefersReducedMotion()) {
      cur.current = target;
      setV(target);
      return;
    }
    const ms = tweenMs(from, target, unit);
    const t0 = performance.now();
    const step = (t: number) => {
      const k = (t - t0) / ms;
      const x = k >= 1 ? target : tweenAt(from, target, k);
      cur.current = x;
      setV(x);
      if (k < 1) raf.current = requestAnimationFrame(step);
    };
    raf.current = requestAnimationFrame(step);
    return () => cancelAnimationFrame(raf.current);
  }, [target, unit]);

  return v;
}
