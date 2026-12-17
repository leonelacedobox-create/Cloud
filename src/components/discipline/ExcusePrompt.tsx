import { useState } from 'react';
import { Button } from '@/components/ui/Button';
import { FreshAlert } from '@/components/ui/Changed';
import { excuseLog, pendingExcuse } from '@/core/discipline/excuses';
import { REASON_TEXT } from '@/core/discipline/verdict';
import { useStore } from '@/core/storage/persisted';
import { dayKey, fmtDay } from '@/core/time/dates';
import { daysStore, EXCUSE_MAX, setNote } from '@/state/days';
import { missionStartDay, useDiscipline } from '@/state/ledger';
import { notify } from '@/state/notify';
import { dec } from '@/core/format/number';

/** Día fallado sin excusa escrita: el HUD la pide hasta que la escribas. Mirarla de frente es parte del castigo. */
export function ExcusePrompt() {
  const d = useDiscipline();
  const days = useStore(daysStore);
  const [text, setText] = useState('');
  if (!d) return null;
  const today = dayKey();
  const p = pendingExcuse(excuseLog(d.ledger, (k) => days[k]?.note, missionStartDay(d.src.profile), today), today);
  if (!p) return null;
  const save = () => {
    if (!text.trim()) return;
    setNote(text, p.day);
    setText('');
    notify({ key: 'excuse', tone: 'active', title: 'Excusa registrada', body: 'Queda en el historial. Que no se repita.', quiet: true });
  };
  return (
    <FreshAlert fresh={`excuse:${p.day}`} data-keep-color aria-label={`Excusa del ${fmtDay(p.day)}`} className="border border-alert bg-panel p-3">
      <p className="text-xs font-black uppercase tracking-[0.2em] text-alert">✘ Día fallado · {fmtDay(p.day)}</p>
      <p className="mt-1 text-[0.6875rem] font-semibold uppercase tracking-[0.08em] text-ink">
        {p.reasons.map((r) => REASON_TEXT[r]).join(' · ')} · +{dec(p.penaltyKm)} km{p.shield ? ' (escudo ×2)' : ''}
      </p>
      <label className="mt-3 block">
        <span className="hud-label">¿Cuál fue la excusa? Escribila.</span>
        <textarea
          value={text}
          maxLength={EXCUSE_MAX}
          rows={2}
          onChange={(e) => setText(e.target.value)}
          className="mt-1 block w-full resize-none border border-line bg-void p-2 text-sm text-ink outline-none focus:border-brand"
          placeholder="Sin vueltas: qué pasó"
        />
      </label>
      <div className="mt-2 flex items-center justify-between gap-3">
        <span className="text-[0.625rem] tabular-nums text-dim">
          {text.length}/{EXCUSE_MAX}
        </span>
        <Button className="w-auto" onClick={save} disabled={!text.trim()}>
          Registrar
        </Button>
      </div>
    </FreshAlert>
  );
}
