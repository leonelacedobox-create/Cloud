import { X } from 'lucide-react';
import { useEffect, useRef } from 'react';
import type { ReactNode } from 'react';

interface ModalProps {
  title: string;
  onClose: () => void;
  children: ReactNode;
}

/** Panel a pantalla casi completa que sube desde abajo. */
export function Modal({ title, onClose, children }: ModalProps) {
  const ref = useRef<HTMLDialogElement>(null);

  useEffect(() => {
    const dialog = ref.current;
    dialog?.showModal();
    return () => dialog?.close();
  }, []);

  return (
    <dialog
      ref={ref}
      aria-label={title}
      onCancel={(event) => {
        // El selector de archivos también emite "cancel" y burbujea hasta aquí.
        if (event.target !== event.currentTarget) return;
        event.preventDefault();
        onClose();
      }}
      className="mx-auto mt-auto mb-0 max-h-[92dvh] w-full max-w-lg overflow-y-auto overscroll-contain rounded-t-3xl bg-slate-900 text-slate-100 backdrop:bg-black/70 sm:my-auto sm:rounded-3xl"
    >
      <header className="sticky top-0 z-10 flex items-center justify-between gap-2 bg-slate-900 py-2 pr-2 pl-4">
        <h2 className="text-lg font-bold">{title}</h2>
        <button type="button" className="btn-icon" onClick={onClose} aria-label="Cerrar">
          <X />
        </button>
      </header>
      <div className="px-4 pb-[calc(1rem+env(safe-area-inset-bottom))]">{children}</div>
    </dialog>
  );
}
