import { useEffect, useRef, type ReactNode } from 'react';

interface AppShellProps {
  top?: ReactNode;
  bottom?: ReactNode;
  /** Al cambiar, el área central vuelve arriba (cambio de pestaña). */
  scrollKey?: string;
  children: ReactNode;
}

/**
 * Contenedor raíz móvil: ocupa la pantalla completa, respeta safe-areas y
 * solo scrollea el área central (el documento queda fijo, sin rebote).
 */
export function AppShell({ top, bottom, scrollKey, children }: AppShellProps) {
  const main = useRef<HTMLElement>(null);
  const first = useRef(true);
  useEffect(() => {
    // al montar ya está arriba: llamar scrollTo ahí forzaba un layout completo extra en pleno arranque
    if (first.current) {
      first.current = false;
      return;
    }
    main.current?.scrollTo({ top: 0 });
  }, [scrollKey]);

  return (
    <div className="fixed inset-0 flex flex-col bg-void pt-safe pl-safe pr-safe">
      {top}
      <main ref={main} className="min-h-0 flex-1 overflow-y-auto overscroll-contain">
        {children}
      </main>
      {bottom}
      <div className="pb-safe shrink-0" aria-hidden />
    </div>
  );
}
