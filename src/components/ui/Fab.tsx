import type { ReactNode } from 'react';

/** Botón flotante sobre la barra inferior, zona del pulgar derecho. */
export function Fab({ onClick, label, children }: { onClick: () => void; label: string; children: ReactNode }) {
  return (
    <button
      type="button"
      onClick={onClick}
      aria-label={label}
      className="fixed right-4 z-40 flex size-16 items-center justify-center border-2 border-brand bg-void text-brand shadow-[0_0_0_4px_#000] active:bg-brand active:text-void"
      style={{ bottom: 'calc(3.5rem + env(safe-area-inset-bottom, 0px) + 1rem)' }}
    >
      {children}
    </button>
  );
}
