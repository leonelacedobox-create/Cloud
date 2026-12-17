import { Segmented } from '@/components/ui/Segmented';

interface Props<T extends string> {
  label: string;
  value: T;
  options: readonly { value: T; label: string }[];
  onChange: (v: T) => void;
  table: boolean;
  onTable: (v: boolean) => void;
}

/** Fila superior de un gráfico: ventana (segmentado) + alternar tabla. */
export function ChartHead<T extends string>({ label, value, options, onChange, table, onTable }: Props<T>) {
  return (
    <div className="mb-3 flex items-center justify-between gap-2">
      <Segmented label={label} value={value} options={options} onChange={onChange} />
      <button
        type="button"
        aria-pressed={table}
        onClick={() => onTable(!table)}
        className={`min-h-11 border px-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] ${table ? 'border-ink text-ink' : 'border-line text-dim'}`}
      >
        {table ? 'Gráfico' : 'Tabla'}
      </button>
    </div>
  );
}
