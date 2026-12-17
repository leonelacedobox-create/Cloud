import { useMemo, useState } from 'react';
import { Button } from '@/components/ui/Button';
import { Field } from '@/components/ui/Field';
import { Sheet } from '@/components/ui/Sheet';
import { Toggle } from '@/components/ui/Toggle';
import { kcalFromMacros, sumMacros, validateFood, type Macros } from '@/core/food/macros';
import { FOOD_PRESETS, type FoodPreset } from '@/core/food/presets';
import { int, parseDecimal } from '@/core/format/number';
import { useStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import { addFood, daysStore, eatenKcal, getDay, removeFood, setJunk, type FoodEntry } from '@/state/days';
import { isJunk, looksJunk } from '@/core/food/junk';
import { addShortcut, recentFoods, removeShortcut, shortcutsStore } from '@/state/foods';
import { MacroBars } from './MacroBars';

interface Props {
  open: boolean;
  onClose: () => void;
  targets?: Macros | null;
}

/** Consola de ingesta: atajos de un toque, carga manual con macros y registro de hoy. */
export function FoodSheet({ open, onClose, targets }: Props) {
  return (
    <Sheet open={open} onClose={onClose} title="Registrar ingesta">
      {open && <FoodConsole targets={targets ?? null} />}
    </Sheet>
  );
}

const hhmm = (ts: number) => new Date(ts).toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hour12: false });
const macroLine = (f: Partial<Macros>) =>
  f.p === undefined && f.c === undefined && f.f === undefined ? '' : `P ${f.p ?? 0} · C ${f.c ?? 0} · G ${f.f ?? 0}`;

function FoodConsole({ targets }: { targets: Macros | null }) {
  const days = useStore(daysStore);
  const custom = useStore(shortcutsStore);
  const today = dayKey();
  const log = getDay(days, today);
  const [last, setLast] = useState<{ id: string; label: string; kcal: number } | null>(null);
  const [edit, setEdit] = useState(false);

  const recents = useMemo(
    () => recentFoods(days, 4, [...custom, ...FOOD_PRESETS].map((s) => s.label)),
    [days, custom],
  );

  const quick = (s: FoodPreset) => {
    const id = addFood({ kcal: s.kcal, label: s.label, p: s.p, c: s.c, f: s.f });
    setLast({ id, label: s.label, kcal: s.kcal });
  };

  const totals = sumMacros(log.food);

  return (
    <div className="flex flex-col gap-5">
      {last && (
        <div role="status" className="flex items-center justify-between gap-2 border border-ok bg-ok/10 px-3 py-2 text-[0.6875rem] font-bold uppercase tracking-[0.1em] text-ok">
          <span className="min-w-0 truncate">
            ✔ {last.label} · +{int(last.kcal)} kcal
          </span>
          <button
            type="button"
            className="min-h-11 shrink-0 border border-ok px-2 text-[0.625rem] tracking-[0.2em]"
            onClick={() => (removeFood(last.id), setLast(null))}
          >
            Deshacer
          </button>
        </div>
      )}

      <section>
        <div className="mb-2 flex items-center justify-between">
          <h3 className="hud-caption">Atajos · 1 toque</h3>
          {custom.length > 0 && (
            <button type="button" onClick={() => setEdit((e) => !e)} className="min-h-11 px-2 text-[0.625rem] uppercase tracking-[0.2em] text-dim">
              {edit ? 'Listo' : 'Editar'}
            </button>
          )}
        </div>
        <div className="grid grid-cols-2 gap-2">
          {[...custom, ...recents, ...FOOD_PRESETS].map((s) => {
            const mine = custom.some((c) => c.id === s.id);
            const recent = s.id.startsWith('recent:');
            return (
              <button
                key={s.id}
                type="button"
                onClick={() => (edit && mine ? removeShortcut(s.id) : quick(s))}
                className={`flex min-h-12 flex-col items-start justify-center border px-2.5 py-1.5 text-left active:bg-void ${
                  edit && mine ? 'border-alert' : mine ? 'border-active/60' : 'border-line'
                }`}
              >
                <span className="w-full truncate text-[0.6875rem] font-bold uppercase tracking-[0.08em] text-ink">
                  {edit && mine ? '✘ ' : recent ? '↺ ' : ''}
                  {s.label}
                </span>
                <span className="text-[0.625rem] tabular-nums text-dim">{int(s.kcal)} kcal</span>
              </button>
            );
          })}
        </div>
      </section>

      <ManualForm onSaved={(e) => setLast(e)} />

      <section>
        <h3 className="mb-2 hud-caption">
          Hoy · {int(eatenKcal(log))} kcal · {log.food.length} registro{log.food.length === 1 ? '' : 's'}
        </h3>
        {targets && (
          <div className="mb-3">
            <MacroBars totals={totals} targets={targets} />
          </div>
        )}
        {log.food.length === 0 ? (
          <p className="text-[0.625rem] uppercase tracking-[0.2em] text-dim">Sin ingestas registradas.</p>
        ) : (
          <ul>
            {[...log.food].reverse().map((f) => (
              <FoodRow key={f.id} f={f} />
            ))}
          </ul>
        )}
      </section>
    </div>
  );
}

const dayKeyOf = (ts: number) => dayKey(new Date(ts));

function FoodRow({ f }: { f: FoodEntry }) {
  const [armed, setArmed] = useState(false);
  const junk = isJunk(f);
  return (
    <li className="flex min-h-12 items-center gap-3 border-b border-line py-1.5 last:border-b-0">
      <span className="w-11 shrink-0 text-[0.625rem] tabular-nums text-dim">{hhmm(f.ts)}</span>
      <span className="min-w-0 flex-1">
        <span className="block truncate text-xs font-bold uppercase tracking-[0.08em]">{f.label ?? 'Sin nombre'}</span>
        {macroLine(f) && <span className="block text-[0.625rem] tabular-nums text-dim">{macroLine(f)}</span>}
      </span>
      <span className="shrink-0 text-sm font-bold tabular-nums">{int(f.kcal)}</span>
      <button
        type="button"
        aria-pressed={junk}
        aria-label={`Chatarra: ${f.label ?? 'ingesta'}`}
        onClick={() => setJunk(f.id, !junk, dayKeyOf(f.ts))}
        className={`flex h-11 shrink-0 items-center justify-center border px-1.5 text-[0.5625rem] font-bold uppercase tracking-[0.1em] ${junk ? 'border-alert bg-alert/15 text-alert' : 'border-line text-mute'}`}
      >
        Chat.
      </button>
      <button
        type="button"
        aria-label={armed ? 'Confirmar borrado' : `Borrar ${f.label ?? 'ingesta'}`}
        onClick={() => (armed ? removeFood(f.id) : setArmed(true))}
        onBlur={() => setArmed(false)}
        className={`flex h-11 min-w-11 shrink-0 items-center justify-center border px-2 text-[0.625rem] font-bold uppercase ${
          armed ? 'border-alert bg-alert text-void' : 'border-line text-dim'
        }`}
      >
        {armed ? 'Borrar' : '✕'}
      </button>
    </li>
  );
}

function ManualForm({ onSaved }: { onSaved: (e: { id: string; label: string; kcal: number }) => void }) {
  const [label, setLabel] = useState('');
  const [kcal, setKcal] = useState('');
  const [p, setP] = useState('');
  const [c, setC] = useState('');
  const [f, setF] = useState('');
  const [keep, setKeep] = useState(false);
  const [junk, setJunkFlag] = useState<boolean | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const junkOn = junk ?? looksJunk(label);

  const n = (s: string) => (s.trim() === '' ? null : parseDecimal(s));
  const bad = [kcal, p, c, f].some((s) => s.trim() !== '' && parseDecimal(s) === null);
  const fromMacros = kcalFromMacros({ p: n(p) ?? 0, c: n(c) ?? 0, f: n(f) ?? 0 });
  const kc = n(kcal);
  const mismatch = kc !== null && fromMacros > 0 && Math.abs(fromMacros - kc) / kc > 0.2;

  const save = () => {
    if (bad) return setErr('Números inválidos.');
    const r = validateFood({ label, kcal: kc, p: n(p), c: n(c), f: n(f) });
    if (!r.ok) return setErr(r.error);
    const id = addFood({ ...r.value, ...(junkOn !== looksJunk(r.value.label) ? { junk: junkOn } : {}) });
    if (keep && r.value.label) addShortcut(r.value);
    onSaved({ id, label: r.value.label ?? 'Ingesta', kcal: r.value.kcal });
    setLabel('');
    setKcal('');
    setP('');
    setC('');
    setF('');
    setKeep(false);
    setJunkFlag(null);
    setErr(null);
  };
  const clear = () => setErr(null);

  return (
    <section className="flex flex-col gap-3 border-t border-line pt-4">
      <h3 className="hud-caption">Carga manual</h3>
      <Field label="Nombre (opcional)" placeholder="Ej: milanesa al horno" maxLength={40} value={label} onChange={(e) => (setLabel(e.target.value), clear())} />
      <Field
        label="Calorías"
        big
        inputMode="decimal"
        placeholder={fromMacros > 0 ? String(Math.round(fromMacros)) : '0'}
        suffix="KCAL"
        value={kcal}
        onChange={(e) => (setKcal(e.target.value), clear())}
        onKeyDown={(e) => e.key === 'Enter' && save()}
        error={err}
      />
      <div className="grid grid-cols-3 gap-2">
        {[100, 250, 500].map((k) => (
          <Button key={k} tone="ghost" onClick={() => setKcal(String((kc ?? 0) + k))}>
            +{k}
          </Button>
        ))}
      </div>
      <div className="grid grid-cols-3 gap-2">
        <Field label="Prot." inputMode="decimal" placeholder="0" suffix="g" value={p} onChange={(e) => (setP(e.target.value), clear())} />
        <Field label="Carb." inputMode="decimal" placeholder="0" suffix="g" value={c} onChange={(e) => (setC(e.target.value), clear())} />
        <Field label="Grasa" inputMode="decimal" placeholder="0" suffix="g" value={f} onChange={(e) => (setF(e.target.value), clear())} />
      </div>
      {fromMacros > 0 && (
        <p className={`text-[0.625rem] uppercase tracking-[0.15em] ${mismatch ? 'text-alert' : 'text-dim'}`}>
          Según macros: {int(fromMacros)} kcal{mismatch ? ' · no coincide con lo cargado' : kc === null ? ' · se usará este valor' : ''}
        </p>
      )}
      <Toggle label="Chatarra" hint="Corta la racha de días limpios" on={junkOn} onChange={setJunkFlag} />
      <Toggle
        label="Guardar como atajo"
        hint={label.trim() ? 'Aparece arriba para cargarlo en 1 toque' : 'Requiere nombre'}
        on={keep && !!label.trim()}
        onChange={setKeep}
      />
      <Button size="lg" onClick={save}>
        Registrar
      </Button>
    </section>
  );
}
