import type { ReactNode } from 'react';

/** Fila clave/valor del HUD. */
export function KV({ k, v, tone = 'text-ink' }: { k: string; v: ReactNode; tone?: string }) {
  return (
    // si el valor no entra al lado de la clave baja al renglón de abajo, alineado a la derecha: nunca parte la clave
    <div className="flex flex-wrap items-baseline justify-between gap-x-4 border-b border-line py-1.5 last:border-b-0">
      <dt className="text-[0.625rem] uppercase tracking-[0.2em] text-dim">{k}</dt>
      <dd className={`ml-auto text-right text-xs font-medium ${tone}`}>{v}</dd>
    </div>
  );
}
