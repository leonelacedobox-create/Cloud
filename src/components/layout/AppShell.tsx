import type { ReactNode } from 'react';

interface AppShellProps {
  top?: ReactNode;
  bottom?: ReactNode; // reservado: barra de navegación (0.0.2)
  children: ReactNode;
}

/**
 * Contenedor raíz móvil: ocupa la pantalla completa, respeta safe-areas y
 * solo scrollea el área central (el documento queda fijo, sin rebote).
 */
export function AppShell({ top, bottom, children }: AppShellProps) {
  return (
    <div className="fixed inset-0 flex flex-col bg-void pt-safe pl-safe pr-safe">
      {top}
      <main className="min-h-0 flex-1 overflow-y-auto overscroll-contain">{children}</main>
      {bottom}
      <div className="pb-safe shrink-0" aria-hidden />
    </div>
  );
}
