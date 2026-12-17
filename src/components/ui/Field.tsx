import type { InputHTMLAttributes, ReactNode } from 'react';

interface Props extends InputHTMLAttributes<HTMLInputElement> {
  label: string;
  suffix?: ReactNode;
  error?: string | null;
  big?: boolean;
}

/** Campo de entrada táctico. */
export function Field({ label, suffix, error, big = false, className = '', ...rest }: Props) {
  return (
    <label className={`block ${className}`}>
      <span className="mb-2 block text-[10px] font-semibold uppercase tracking-[0.3em] text-dim">{label}</span>
      <span
        className={`flex items-center border bg-void px-3 focus-within:border-active ${error ? 'border-alert' : 'border-line'}`}
      >
        <input
          {...rest}
          className={`min-w-0 flex-1 bg-transparent py-3 font-bold text-ink outline-none placeholder:text-mute ${
            big ? 'text-4xl' : 'text-lg'
          }`}
        />
        {suffix && <span className="pl-2 text-xs font-semibold uppercase tracking-[0.2em] text-dim">{suffix}</span>}
      </span>
      {error && <span className="mt-2 block text-[11px] uppercase tracking-[0.1em] text-alert">{error}</span>}
    </label>
  );
}
