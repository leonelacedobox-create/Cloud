import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { haptic } from '@/state/feedback';

type Tone = 'active' | 'ok' | 'alert';

const BORDER: Record<Tone, string> = { active: 'border-active text-active', ok: 'border-ok text-ok', alert: 'border-alert text-alert' };
const FILL: Record<Tone, string> = { active: 'bg-active', ok: 'bg-ok', alert: 'bg-alert' };

interface Props {
  onConfirm: () => void;
  holdMs?: number;
  tone?: Tone;
  children: ReactNode;
  className?: string;
}

/**
 * Botón de mantener presionado: evita toques accidentales con sudor o en el bolsillo.
 * Soltar antes de tiempo cancela. Teclado: mantener Espacio/Enter.
 */
export function HoldButton({ onConfirm, holdMs = 1200, tone = 'alert', children, className = '' }: Props) {
  const [p, setP] = useState(0);
  const raf = useRef(0);
  const t0 = useRef<number | null>(null);
  const done = useRef(false);

  const cancel = useCallback(() => {
    cancelAnimationFrame(raf.current);
    t0.current = null;
    if (!done.current) setP(0);
  }, []);

  const loop = useCallback(() => {
    if (t0.current === null) return;
    const v = Math.min(1, (performance.now() - t0.current) / holdMs);
    setP(v);
    if (v >= 1) {
      done.current = true;
      t0.current = null;
      haptic(40);
      onConfirm();
      setTimeout(() => {
        done.current = false;
        setP(0);
      }, 250);
      return;
    }
    raf.current = requestAnimationFrame(loop);
  }, [holdMs, onConfirm]);

  const begin = () => {
    if (t0.current !== null || done.current) return;
    t0.current = performance.now();
    haptic(10);
    raf.current = requestAnimationFrame(loop);
  };

  useEffect(() => () => cancelAnimationFrame(raf.current), []);

  return (
    <button
      type="button"
      className={`relative h-16 w-full touch-none select-none overflow-hidden border-2 bg-void font-bold uppercase tracking-[0.15em] ${BORDER[tone]} ${className}`}
      onPointerDown={(e) => {
        e.currentTarget.setPointerCapture?.(e.pointerId);
        begin();
      }}
      onPointerUp={cancel}
      onPointerCancel={cancel}
      onPointerLeave={cancel}
      onContextMenu={(e) => e.preventDefault()}
      onKeyDown={(e) => {
        if ((e.key === ' ' || e.key === 'Enter') && !e.repeat) {
          e.preventDefault();
          begin();
        }
      }}
      onKeyUp={(e) => (e.key === ' ' || e.key === 'Enter') && cancel()}
      aria-label={`${typeof children === 'string' ? children : ''} (mantener presionado)`}
    >
      <span className={`absolute inset-y-0 left-0 ${FILL[tone]}`} style={{ width: `${p * 100}%` }} aria-hidden />
      <span className={`relative flex flex-col items-center leading-tight ${p > 0.5 ? 'text-void' : ''}`}>
        <span className="text-sm">{children}</span>
        <span className="text-[0.5625rem] font-semibold tracking-[0.2em] opacity-70">Mantené presionado</span>
      </span>
    </button>
  );
}
