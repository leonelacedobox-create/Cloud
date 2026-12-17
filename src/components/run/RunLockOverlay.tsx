import { useEffect, useRef } from 'react';
import { HoldButton } from '@/components/ui/HoldButton';
import { useReadable } from '@/core/store/store';
import { runLockStore, UNLOCK_HOLD_MS, unlockRun } from '@/state/runLock';

/** Capa de bloqueo: se traga todo toque salvo mantener el botón de desbloqueo. Los números siguen a la vista. */
export function RunLockOverlay() {
  const locked = useReadable(runLockStore);
  const box = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (locked) box.current?.querySelector('button')?.focus();
  }, [locked]);
  if (!locked) return null;
  return (
    <div
      ref={box}
      role="dialog"
      aria-modal="true"
      aria-label="Pantalla bloqueada"
      data-runlock
      className="fixed inset-0 z-[2000] flex touch-none select-none flex-col justify-between bg-void/15 p-3"
      onContextMenu={(e) => e.preventDefault()}
    >
      <p className="mx-auto mt-1 border border-active bg-void px-3 py-1 text-[0.625rem] font-bold uppercase tracking-[0.3em] text-active">
        ■ Bloqueado · toques ignorados
      </p>
      <div className="bg-void/80 pb-[env(safe-area-inset-bottom)]">
        <HoldButton tone="active" holdMs={UNLOCK_HOLD_MS} onConfirm={unlockRun} className="w-full">
          Desbloquear
        </HoldButton>
      </div>
    </div>
  );
}
