import { Minus, Plus } from 'lucide-react';
import { useState } from 'react';

interface NumberFieldProps {
  label: string;
  value: number;
  onChange: (value: number) => void;
  min: number;
  max: number;
  step: number;
  /** Solo enteros. */
  integer?: boolean;
  /** Tamaño para leer y tocar a distancia durante el entrenamiento. */
  large?: boolean;
  /** Etiqueta a la izquierda en lugar de encima, para ahorrar altura. */
  inline?: boolean;
}

/** Número con botones − y +, y escritura directa (admite coma decimal). */
export function NumberField({
  label,
  value,
  onChange,
  min,
  max,
  step,
  integer,
  large,
  inline,
}: NumberFieldProps) {
  const height = large ? 'h-18' : 'h-12';
  // Mientras se escribe se conserva el texto tal cual ("12," o vacío).
  const [draft, setDraft] = useState<string | null>(null);
  const text = draft ?? String(value).replace('.', ',');
  const clamp = (next: number) => Math.min(max, Math.max(min, next));

  const type = (typed: string) => {
    setDraft(typed);
    const parsed = Number(typed.replace(',', '.'));
    if (typed.trim() !== '' && Number.isFinite(parsed) && parsed >= min && parsed <= max) {
      onChange(integer ? Math.round(parsed) : parsed);
    }
  };

  return (
    <div role="group" aria-label={label} className={inline ? 'flex items-center gap-3' : 'min-w-0'}>
      <span
        className={`text-slate-400 ${inline ? 'flex-1' : 'mb-1 block truncate text-xs font-medium'}`}
      >
        {label}
      </span>
      <div
        className={`flex items-center rounded-xl border border-slate-700 bg-slate-900 ${inline ? 'w-44' : ''}`}
      >
        <button
          type="button"
          className={`${height} flex w-11 shrink-0 items-center justify-center rounded-l-xl text-slate-300 active:bg-slate-700 disabled:opacity-30`}
          onClick={() => onChange(clamp(value - step))}
          disabled={value <= min}
          aria-label={`Bajar ${label}`}
        >
          <Minus size={18} />
        </button>
        {/* El número se encoge si no cabe: cortado, 42,5 se leería 42. */}
        <span className="min-w-0 flex-1 [container-type:inline-size]">
          <input
            className={`${height} w-full min-w-0 bg-transparent text-center font-bold tabular-nums`}
            inputMode={integer ? 'numeric' : 'decimal'}
            aria-label={label}
            value={text}
            style={{
              fontSize: `min(${large ? '2.25rem' : '1.125rem'}, ${150 / Math.max(text.length, 1)}cqw)`,
            }}
            onChange={(event) => type(event.target.value)}
            onFocus={(event) => event.target.select()}
            onBlur={() => setDraft(null)}
          />
        </span>
        <button
          type="button"
          className={`${height} flex w-11 shrink-0 items-center justify-center rounded-r-xl text-slate-300 active:bg-slate-700 disabled:opacity-30`}
          onClick={() => onChange(clamp(value + step))}
          disabled={value >= max}
          aria-label={`Subir ${label}`}
        >
          <Plus size={18} />
        </button>
      </div>
    </div>
  );
}
