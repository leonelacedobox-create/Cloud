interface Option<T extends string> {
  value: T;
  label: string;
}

interface Props<T extends string> {
  value: T;
  options: readonly Option<T>[];
  onChange: (v: T) => void;
  label: string;
}

/** Selector segmentado compacto (filtros de rango, modos). */
export function Segmented<T extends string>({ value, options, onChange, label }: Props<T>) {
  return (
    <div role="radiogroup" aria-label={label} className="flex border border-line">
      {options.map((o) => {
        const on = o.value === value;
        return (
          <button
            key={o.value}
            type="button"
            role="radio"
            aria-checked={on}
            onClick={() => onChange(o.value)}
            className={`min-h-9 px-3 text-[10px] font-bold uppercase tracking-[0.2em] ${on ? 'bg-active text-void' : 'text-dim active:bg-void'}`}
          >
            {o.label}
          </button>
        );
      })}
    </div>
  );
}
