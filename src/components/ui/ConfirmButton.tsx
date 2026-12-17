import { useEffect, useState, type ReactNode } from 'react';

interface Props {
  onConfirm: () => void;
  children: ReactNode;
  armedLabel?: string;
  tone?: 'alert' | 'active';
  className?: string;
}

/** Acción destructiva en dos toques: el primero arma (3 s), el segundo ejecuta. */
export function ConfirmButton({ onConfirm, children, armedLabel = 'Tocá otra vez para confirmar', tone = 'alert', className = '' }: Props) {
  const [armed, setArmed] = useState(false);

  useEffect(() => {
    if (!armed) return;
    const t = setTimeout(() => setArmed(false), 3000);
    return () => clearTimeout(t);
  }, [armed]);

  const color = tone === 'alert' ? 'border-alert text-alert' : 'border-active text-active';
  const armedColor = tone === 'alert' ? 'bg-alert text-void' : 'bg-active text-void';

  return (
    <button
      type="button"
      onClick={() => {
        if (armed) {
          setArmed(false);
          onConfirm();
        } else setArmed(true);
      }}
      className={`h-12 w-full border px-4 text-xs font-bold uppercase tracking-[0.2em] ${armed ? armedColor : color} ${className}`}
    >
      {armed ? armedLabel : children}
    </button>
  );
}
