import type { ButtonHTMLAttributes } from 'react';

type Tone = 'brand' | 'active' | 'ok' | 'alert' | 'ghost';

const TONES: Record<Tone, string> = {
  brand: 'bg-brand text-void border-brand',
  active: 'bg-active text-void border-active',
  ok: 'bg-ok text-void border-ok',
  alert: 'bg-alert text-void border-alert',
  ghost: 'bg-transparent text-ink border-line',
};

interface Props extends ButtonHTMLAttributes<HTMLButtonElement> {
  tone?: Tone;
  size?: 'md' | 'lg';
}

/** Botón táctico. `lg` = 56px de alto para uso con el pulgar. */
export function Button({ tone = 'brand', size = 'md', className = '', ...rest }: Props) {
  const h = size === 'lg' ? 'h-14 text-sm' : 'h-12 text-xs';
  const w = /(^|\s)(w-|flex-1|basis-)/.test(className) ? '' : 'w-full';
  return (
    <button
      type="button"
      {...rest}
      className={`${h} ${w} border px-4 font-bold uppercase tracking-[0.2em] transition-opacity active:opacity-70 disabled:opacity-30 ${TONES[tone]} ${className}`}
    />
  );
}
