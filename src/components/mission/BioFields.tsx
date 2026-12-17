import { Field } from '@/components/ui/Field';
import { parseDecimal } from '@/core/format/number';
import { ACTIVITY_LABEL, isBio, type Activity, type Bio, type Sex } from '@/core/mission/metabolism';

export interface BioDraft {
  sex: Sex | null;
  birthYear: string;
  heightCm: string;
  activity: Activity;
}

export const emptyBioDraft = (b?: Bio): BioDraft =>
  b
    ? { sex: b.sex, birthYear: String(b.birthYear), heightCm: String(b.heightCm), activity: b.activity }
    : { sex: null, birthYear: '', heightCm: '', activity: 'sedentario' };

export function parseBio(d: BioDraft, now: Date = new Date()): { bio: Bio | null; error: string | null } {
  if (!d.sex) return { bio: null, error: 'Elegí sexo biológico (cambia la fórmula).' };
  const by = parseDecimal(d.birthYear);
  const h = parseDecimal(d.heightCm);
  if (by === null || by < now.getFullYear() - 100 || by > now.getFullYear() - 14)
    return { bio: null, error: 'Año de nacimiento inválido.' };
  if (h === null) return { bio: null, error: 'Altura inválida.' };
  const bio = { sex: d.sex, birthYear: Math.round(by), heightCm: Math.round(h), activity: d.activity };
  return isBio(bio) ? { bio, error: null } : { bio: null, error: 'Altura fuera de rango (120–230 cm).' };
}

function Choice<T extends string>({ value, options, onChange }: { value: T | null; options: [T, string][]; onChange: (v: T) => void }) {
  return (
    <div className="grid gap-2" style={{ gridTemplateColumns: `repeat(${Math.min(options.length, 2)}, minmax(0,1fr))` }}>
      {options.map(([v, label]) => (
        <button
          key={v}
          type="button"
          onClick={() => onChange(v)}
          aria-pressed={value === v}
          className={`min-h-12 border px-2 py-2 text-[11px] font-bold uppercase tracking-[0.15em] ${
            value === v ? 'border-active bg-active text-void' : 'border-line text-dim'
          }`}
        >
          {label}
        </button>
      ))}
    </div>
  );
}

/** Campos de biometría: sexo, año de nacimiento, altura y actividad base. */
export function BioFields({ value, onChange, error }: { value: BioDraft; onChange: (d: BioDraft) => void; error?: string | null }) {
  return (
    <div className="flex flex-col gap-4">
      <div>
        <span className="mb-2 block text-[10px] font-semibold uppercase tracking-[0.3em] text-dim">Sexo biológico</span>
        <Choice<Sex> value={value.sex} options={[['m', 'Masculino'], ['f', 'Femenino']]} onChange={(sex) => onChange({ ...value, sex })} />
      </div>
      <div className="grid grid-cols-2 gap-3">
        <Field
          label="Nacimiento"
          inputMode="numeric"
          placeholder="1990"
          value={value.birthYear}
          onChange={(e) => onChange({ ...value, birthYear: e.target.value })}
        />
        <Field
          label="Altura"
          inputMode="numeric"
          placeholder="175"
          suffix="CM"
          value={value.heightCm}
          onChange={(e) => onChange({ ...value, heightCm: e.target.value })}
        />
      </div>
      <div>
        <span className="mb-2 block text-[10px] font-semibold uppercase tracking-[0.3em] text-dim">Actividad sin entrenar</span>
        <div className="flex flex-col gap-2">
          {(Object.keys(ACTIVITY_LABEL) as Activity[]).map((a) => (
            <button
              key={a}
              type="button"
              onClick={() => onChange({ ...value, activity: a })}
              aria-pressed={value.activity === a}
              className={`h-11 border px-3 text-left text-[11px] font-semibold uppercase tracking-[0.12em] ${
                value.activity === a ? 'border-active text-active' : 'border-line text-dim'
              }`}
            >
              {value.activity === a ? '■ ' : '□ '}
              {ACTIVITY_LABEL[a]}
            </button>
          ))}
        </div>
      </div>
      {error && <p className="text-[11px] uppercase tracking-[0.1em] text-alert">{error}</p>}
    </div>
  );
}
