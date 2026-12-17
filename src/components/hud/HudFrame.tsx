import type { ReactNode } from 'react';

export type HudAccent = 'alert' | 'ok' | 'active' | 'line';

// Clases estáticas para que Tailwind las detecte.
const CORNER: Record<HudAccent, string> = {
  alert: 'border-alert',
  ok: 'border-ok',
  active: 'border-active',
  line: 'border-mute',
};
const LABEL: Record<HudAccent, string> = {
  alert: 'text-alert',
  ok: 'text-ok',
  active: 'text-active',
  line: 'text-dim',
};

interface HudFrameProps {
  label?: string;
  accent?: HudAccent;
  className?: string;
  children?: ReactNode;
}

/** Panel táctico: fondo carbón, borde fino y esquinas marcadas en color de estado. */
export function HudFrame({ label, accent = 'line', className = '', children }: HudFrameProps) {
  const c = CORNER[accent];
  return (
    <section className={`relative border border-line bg-panel p-4 ${className}`}>
      <span className={`pointer-events-none absolute -left-px -top-px size-2.5 border-l-2 border-t-2 transition-colors duration-500 ${c}`} />
      <span className={`pointer-events-none absolute -right-px -top-px size-2.5 border-r-2 border-t-2 transition-colors duration-500 ${c}`} />
      <span className={`pointer-events-none absolute -bottom-px -left-px size-2.5 border-b-2 border-l-2 transition-colors duration-500 ${c}`} />
      <span className={`pointer-events-none absolute -bottom-px -right-px size-2.5 border-b-2 border-r-2 transition-colors duration-500 ${c}`} />
      {label && (
        <h2 className={`mb-3 text-xs font-semibold uppercase tracking-[0.22em] transition-colors duration-500 ${LABEL[accent]}`}>
          // {label}
        </h2>
      )}
      {children}
    </section>
  );
}
