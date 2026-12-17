import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { excuseLog, reasonCounts } from '@/core/discipline/excuses';
import { REASON_TEXT } from '@/core/discipline/verdict';
import { useStore } from '@/core/storage/persisted';
import { dayKey, fmtDay } from '@/core/time/dates';
import { daysStore } from '@/state/days';
import { missionStartDay, useDiscipline } from '@/state/ledger';
import { dec } from '@/core/format/number';

const PAGE = 15;

/** Historial de excusas: cada día fallado con su motivo, el castigo y lo que escribiste. */
export function ExcuseLogCard() {
  const d = useDiscipline();
  const days = useStore(daysStore);
  const [shown, setShown] = useState(PAGE);
  if (!d) return null;
  const rows = excuseLog(d.ledger, (k) => days[k]?.note, missionStartDay(d.src.profile), dayKey());
  const top = reasonCounts(rows);
  const written = rows.filter((r) => r.note).length;
  return (
    <HudFrame label={`Historial de excusas · ${rows.length}`} accent={rows.length ? 'alert' : 'ok'}>
      {!rows.length ? (
        <p className="text-xs uppercase tracking-[0.12em] text-ok">Ningún día fallado. Ninguna excusa. Así se hace.</p>
      ) : (
        <>
          <p className="hud-label">Talón de Aquiles</p>
          <ul className="mt-1 flex flex-wrap gap-2">
            {top.map((t) => (
              <li key={t.reason} className="border border-alert/60 px-2 py-1 text-[0.625rem] font-bold uppercase tracking-[0.1em] text-alert">
                {REASON_TEXT[t.reason]} ×{t.n}
              </li>
            ))}
          </ul>
          <p className="mt-2 text-[0.625rem] uppercase tracking-[0.12em] text-dim">
            {written} de {rows.length} con excusa escrita
          </p>
          <ul className="mt-3">
            {rows.slice(0, shown).map((r) => (
              <li key={r.day} className="border-t border-line py-2">
                <div className="flex items-baseline justify-between gap-2 text-[0.6875rem] uppercase tracking-[0.08em]">
                  <span className="font-bold text-ink">{fmtDay(r.day)}</span>
                  <span className="tabular-nums text-alert">+{dec(r.penaltyKm)} km{r.shield ? ' ⛨' : ''}</span>
                </div>
                <p className="text-[0.625rem] uppercase tracking-[0.1em] text-dim">{r.reasons.map((x) => REASON_TEXT[x]).join(' · ')}</p>
                <p className={`mt-1 text-xs ${r.note ? 'text-ink' : 'italic text-mute'}`}>{r.note ? `«${r.note}»` : 'Sin excusa escrita'}</p>
              </li>
            ))}
          </ul>
          {rows.length > shown && (
            <button type="button" onClick={() => setShown((n) => n + PAGE)} className="mt-2 min-h-12 w-full border border-line text-[0.625rem] font-bold uppercase tracking-[0.2em] text-dim">
              Ver {Math.min(PAGE, rows.length - shown)} más · quedan {rows.length - shown}
            </button>
          )}
        </>
      )}
    </HudFrame>
  );
}
