import { useRef, useState, type FormEvent } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Field } from '@/components/ui/Field';
import { clampDay, JUMP_PRESETS, presetDay, resolveJump } from '@/core/history/jump';
import { dayKey, type DayKey } from '@/core/time/dates';
import { openDay } from '@/state/calendar';

const CHIP = 'min-h-11 border border-line px-3 text-[0.625rem] font-bold uppercase tracking-[0.15em] text-ink active:bg-void';

/** Salto rápido: atajos, fecha escrita a mano («ayer», «3/11», «hace 10», «lunes») o el almanaque del teléfono. Abre el detalle del día. */
export function DateJump({ start, min }: { start: DayKey; min: DayKey }) {
  const today = dayKey();
  const [text, setText] = useState('');
  const [error, setError] = useState<string | null>(null);
  const picker = useRef<HTMLInputElement>(null);
  const go = (day: DayKey) => {
    setError(null);
    setText('');
    openDay(day);
  };
  const submit = (e: FormEvent) => {
    e.preventDefault();
    const r = resolveJump(text, today, min);
    if ('error' in r) setError(r.error);
    else go(r.day);
  };
  const openPicker = () => {
    const el = picker.current;
    if (!el) return;
    try {
      el.showPicker();
    } catch {
      el.focus();
      el.click();
    }
  };

  return (
    <HudFrame label="Ir a fecha" accent="line">
      <div className="flex flex-wrap gap-1.5" role="group" aria-label="Atajos de fecha">
        {JUMP_PRESETS.map((p) => (
          <button key={p.id} type="button" aria-label={p.aria} onClick={() => go(clampDay(presetDay(p.id, today, start), min, today))} className={CHIP}>
            {p.label}
          </button>
        ))}
        <button type="button" onClick={openPicker} className={CHIP}>
          Almanaque…
        </button>
      </div>
      <input
        ref={picker}
        type="date"
        min={min}
        max={today}
        tabIndex={-1}
        aria-hidden
        className="sr-only"
        onChange={(e) => {
          const v = e.target.value;
          e.target.value = '';
          if (v && v >= min && v <= today) go(v);
        }}
      />
      <form onSubmit={submit} className="mt-3" data-jump-form>
        <Field
          label="O escribila"
          value={text}
          onChange={(e) => {
            setText(e.target.value);
            setError(null);
          }}
          placeholder="ayer, 3/11, hace 10, lunes"
          maxLength={24}
          autoComplete="off"
          enterKeyHint="go"
          error={error}
          suffix={
            <button type="submit" className="-mr-3 min-h-11 border-l border-line px-4 font-bold text-ink active:bg-panel">
              Ir ›
            </button>
          }
        />
      </form>
    </HudFrame>
  );
}
