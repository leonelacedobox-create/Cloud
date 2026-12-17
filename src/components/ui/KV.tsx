import type { ReactNode } from 'react';

/** Fila clave/valor del HUD. */
export function KV({ k, v, tone = 'text-ink' }: { k: string; v: ReactNode; tone?: string }) {
  return (
    <div className="flex items-baseline justify-between gap-4 border-b border-line py-1.5 last:border-b-0">
      <dt className="text-[0.625rem] uppercase tracking-[0.2em] text-dim">{k}</dt>
      <dd className={`text-right text-xs font-medium ${tone}`}>{v}</dd>
    </div>
  );
}
