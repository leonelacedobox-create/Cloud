import { useStore } from '@/core/storage/persisted';
import { setSetting, settingsStore } from '@/state/settings';

/** Atajo al modo solar (contraste máximo a pleno sol), para la pantalla de carrera. */
export function SunButton({ className = '' }: { className?: string }) {
  const { vision } = useStore(settingsStore);
  const on = vision === 'solar';
  return (
    <button
      type="button"
      aria-pressed={on}
      onClick={() => setSetting('vision', on ? 'normal' : 'solar')}
      className={`min-h-11 whitespace-nowrap border px-3 py-2 text-[0.625rem] font-bold uppercase tracking-[0.2em] ${on ? 'border-active bg-active text-void' : 'border-line bg-void text-dim'} ${className}`}
      data-sun={on ? 'on' : 'off'}
    >
      ☀ Sol {on ? 'on' : 'off'}
    </button>
  );
}
