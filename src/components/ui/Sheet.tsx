import { useEffect, type ReactNode } from 'react';
import { IconClose } from '@/components/icons/Icons';

interface Props {
  open: boolean;
  title: string;
  onClose: () => void;
  children: ReactNode;
  tone?: 'brand' | 'active' | 'alert' | 'ok';
}

const BAR = { brand: 'bg-brand', active: 'bg-active', alert: 'bg-alert', ok: 'bg-ok' } as const;

/** Hoja inferior modal: se opera con el pulgar. */
export function Sheet({ open, title, onClose, children, tone = 'brand' }: Props) {
  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && onClose();
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open, onClose]);

  if (!open) return null;
  return (
    <div className="fixed inset-0 z-50 flex flex-col justify-end" role="dialog" aria-modal="true" aria-label={title}>
      <button type="button" data-nopress aria-label="Cerrar" className="absolute inset-0 bg-void/80" onClick={onClose} />
      <div className="relative max-h-[90dvh] overflow-y-auto border-t border-line bg-panel pb-safe pl-safe pr-safe animate-sheet">
        <div className={`h-0.5 ${BAR[tone]}`} />
        <div className="flex items-center justify-between px-4 pt-3">
          <h2 className="text-xs font-bold uppercase tracking-[0.3em]">{title}</h2>
          <button type="button" onClick={onClose} className="-mr-2 flex size-11 items-center justify-center text-dim" aria-label="Cerrar">
            <IconClose />
          </button>
        </div>
        <div className="p-4 pt-2">{children}</div>
      </div>
    </div>
  );
}
