import { useId, useRef, type KeyboardEvent, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { IconClose } from '@/components/icons/Icons';
import { useModal } from './useModal';

interface Props {
  open: boolean;
  title: string;
  onClose: () => void;
  children: ReactNode;
  tone?: 'brand' | 'active' | 'alert' | 'ok';
}

const BAR = { brand: 'bg-brand', active: 'bg-active', alert: 'bg-alert', ok: 'bg-ok' } as const;

/**
 * Hoja inferior modal: se opera con el pulgar. Va en un portal de <body> (ningún transform del
 * padre la descoloca), el resto de la app queda inerte mientras está abierta y Esc cierra solo
 * la de más arriba.
 */
export function Sheet({ open, ...p }: Props) {
  if (!open) return null;
  return createPortal(<Panel {...p} />, document.body);
}

function Panel({ title, onClose, children, tone = 'brand' }: Omit<Props, 'open'>) {
  const ref = useRef<HTMLDivElement>(null);
  const titleId = useId();
  useModal(ref);
  const onKeyDown = (e: KeyboardEvent) => {
    if (e.key !== 'Escape') return;
    // los portales anidados burbujean por el árbol de React: que no cierre también la hoja de abajo
    e.stopPropagation();
    onClose();
  };

  return (
    <div className="fixed inset-0 z-50 flex flex-col justify-end" role="dialog" aria-modal="true" aria-labelledby={titleId} onKeyDown={onKeyDown}>
      <button type="button" data-nopress tabIndex={-1} aria-label="Cerrar" className="absolute inset-0 bg-void/80" onClick={onClose} />
      <div ref={ref} tabIndex={-1} className="relative max-h-[90dvh] overflow-y-auto border-t border-line bg-panel pb-safe pl-safe pr-safe outline-none animate-sheet">
        <div className={`h-0.5 ${BAR[tone]}`} />
        <div className="flex items-center justify-between px-4 pt-3">
          <h2 id={titleId} className="text-xs font-bold uppercase tracking-[0.3em]">
            {title}
          </h2>
          <button type="button" onClick={onClose} className="-mr-2 flex size-11 items-center justify-center text-dim" aria-label="Cerrar">
            <IconClose />
          </button>
        </div>
        <div className="p-4 pt-2">{children}</div>
      </div>
    </div>
  );
}
