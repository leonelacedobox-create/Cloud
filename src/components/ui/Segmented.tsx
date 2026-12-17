interface Option<T extends string> {
  value: T;
  label: string;
}

interface Props<T extends string> {
  value: T;
  options: readonly Option<T>[];
  onChange: (v: T) => void;
  label: string;
  /** ancho completo, botones parejos y más altos (selector de vista) */
  full?: boolean;
}

/** Selector segmentado compacto (filtros de rango, modos). */
export function Segmented<T extends string>({ value, options, onChange, label, full = false }: Props<T>) {
  return (
    <div role="radiogroup" aria-label={label} className={`flex border border-line ${full ? 'w-full' : ''}`}>
      {options.map((o) => {
        const on = o.value === value;
        return (
          <button
            key={o.value}
            type="button"
            role="radio"
            aria-checked={on}
            onClick={() => onChange(o.value)}
            className={`${full ? 'min-h-11 flex-1' : 'min-h-9'} px-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] ${on ? 'bg-brand text-void' : 'text-dim active:bg-void'}`}
          >
            {o.label}
          </button>
        );
      })}
    </div>
  );
}
