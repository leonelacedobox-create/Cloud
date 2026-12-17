import type { ReactNode } from 'react';

interface Props {
  title: string;
  children: ReactNode;
  aside?: ReactNode;
}

/** Contenedor estándar de pantalla: título táctico + columna de paneles. */
export function Screen({ title, aside, children }: Props) {
  return (
    <div className="screen-stack flex flex-col gap-4 p-4 pb-24">
      <div className="flex items-end justify-between">
        <h1 className="text-sm font-bold uppercase tracking-[0.3em] text-ink">{title}</h1>
        {aside}
      </div>
      {children}
    </div>
  );
}
