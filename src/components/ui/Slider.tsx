import { useId } from 'react';

interface Props {
  label: string;
  value: number;
  min: number;
  max: number;
  step: number;
  onChange: (v: number) => void;
  /** texto del valor actual (ej. «+250 kcal») */
  display: string;
}

/** Deslizador táctico nativo (accesible por teclado y lector de pantalla). */
export function Slider({ label, value, min, max, step, onChange, display }: Props) {
  const id = useId();
  return (
    <div className="py-2">
      <div className="mb-1 flex items-baseline justify-between gap-2">
        <label htmlFor={id} className="text-[0.625rem] font-semibold uppercase tracking-[0.15em] text-dim">
          {label}
        </label>
        <span className={`text-sm font-bold tabular-nums ${value ? 'text-active' : 'text-mute'}`}>{display}</span>
      </div>
      <input
        id={id}
        type="range"
        min={min}
        max={max}
        step={step}
        value={value}
        aria-valuetext={display}
        onChange={(e) => onChange(Number(e.target.value))}
        className="h-8 w-full cursor-pointer accent-brand"
      />
    </div>
  );
}
