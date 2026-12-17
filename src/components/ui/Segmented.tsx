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
  // 4 opciones o más (o etiquetas largas) en una fila de 320 px: menos aire para que ninguna palabra se parta
  const dense = full && (options.length >= 4 || options.reduce((a, o) => a + o.label.length, 0) > 20);
  return (
    // si las opciones no entran en un renglón (pantalla chica, letra grande) bajan enteras al siguiente: ninguna palabra se parte
    <div role="radiogroup" aria-label={label} className={`flex flex-wrap border border-line ${full ? 'w-full' : ''}`}>
      {options.map((o) => {
        const on = o.value === value;
        return (
          <button
            key={o.value}
            type="button"
            role="radio"
            aria-checked={on}
            onClick={() => onChange(o.value)}
            className={`${full ? 'min-h-11 min-w-max flex-1' : 'min-h-11'} whitespace-nowrap ${dense ? 'px-1.5 tracking-[0.1em]' : 'px-3 tracking-[0.2em]'} text-[0.625rem] font-bold uppercase ${on ? 'bg-brand text-void' : 'text-dim active:bg-void'}`}
          >
            {o.label}
          </button>
        );
      })}
    </div>
  );
}
