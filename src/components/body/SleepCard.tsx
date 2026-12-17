import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import {
  SLEEP_GOAL_H,
  SLEEP_LEVEL_TEXT,
  SLEEP_QS,
  fmtSleepH,
  SLEEP_Q_LABEL,
  hoursBetween,
  sleepLevel,
  sleepScore,
  sleepWeek,
  type SleepLevel,
} from '@/core/body/sleep';
import { useStore } from '@/core/storage/persisted';
import { addDays, dayKey } from '@/core/time/dates';
import { daysStore, getDay, setSleep, setSleepQ } from '@/state/days';
import { dec } from '@/core/format/number';

const ACCENT: Record<SleepLevel, 'line' | 'alert' | 'active' | 'ok'> = { none: 'line', debt: 'alert', short: 'active', ok: 'ok' };
const TONE: Record<SleepLevel, string> = { none: 'text-dim', debt: 'text-alert', short: 'text-active', ok: 'text-ok' };
const WD = ['D', 'L', 'M', 'X', 'J', 'V', 'S'];
const MAX_H = 10;
const fmtH = fmtSleepH;
const barTone = (h: number) => (h >= SLEEP_GOAL_H ? 'bg-ok' : h >= 6 ? 'bg-active' : 'bg-alert');

/** Sueño de anoche (horas y calidad) y la semana: sin dormir no se recupera ni se baja. */
export function SleepCard() {
  const today = dayKey();
  const days = useStore(daysStore);
  const log = getDay(days, today);
  const w = sleepWeek((d) => {
    const x = getDay(days, d);
    return { h: x.sleepH, ...(x.sleepQ ? { q: x.sleepQ } : {}) };
  }, today);
  const lvl = sleepLevel(w);
  const [bed, setBed] = useState('');
  const [wake, setWake] = useState('');
  const byClock = hoursBetween(bed, wake);
  const h = log.sleepH;
  return (
    <HudFrame label="Sueño · anoche" accent={ACCENT[lvl]}>
      <div className="flex items-center justify-between gap-2" data-sleep={h ?? 'none'}>
        <button type="button" onClick={() => setSleep(Math.max(0, (h ?? 7) - 0.5))} aria-label="Restar media hora de sueño" className="flex size-11 shrink-0 items-center justify-center border border-line text-lg text-dim active:bg-void">
          −
        </button>
        <p className="min-w-0 text-center">
          <span className={`block text-4xl font-black leading-none tabular-nums ${h === null ? 'text-dim' : h >= SLEEP_GOAL_H ? 'text-ok' : h >= 6 ? 'text-active' : 'text-alert'}`}>{h === null ? '—' : fmtH(h)}</span>
          <span className="hud-label">{h === null ? 'Sin cargar' : `h dormidas · puntaje ${sleepScore(h, log.sleepQ)}`}</span>
        </p>
        <button type="button" onClick={() => setSleep((h ?? 6.5) + 0.5)} aria-label="Sumar media hora de sueño" className="flex size-11 shrink-0 items-center justify-center border border-line text-lg text-dim active:bg-void">
          +
        </button>
      </div>
      <div className="mt-2 flex flex-wrap items-end gap-2 text-[0.625rem] uppercase tracking-[0.1em] text-dim">
        <label className="flex flex-col gap-0.5">
          Me acosté
          <input type="time" value={bed} onChange={(e) => setBed(e.target.value)} className="h-11 w-24 border border-line bg-void px-1 text-xs text-ink" />
        </label>
        <label className="flex flex-col gap-0.5">
          Me levanté
          <input type="time" value={wake} onChange={(e) => setWake(e.target.value)} className="h-11 w-24 border border-line bg-void px-1 text-xs text-ink" />
        </label>
        <button
          type="button"
          disabled={byClock === null}
          onClick={() => {
            if (byClock === null) return;
            setSleep(byClock);
            setBed('');
            setWake('');
          }}
          className="h-11 flex-1 border border-active px-2 text-[0.625rem] font-bold uppercase tracking-[0.1em] text-active disabled:border-line disabled:text-dim"
        >
          {byClock === null ? 'Por horario' : `Cargar ${fmtH(byClock)} h`}
        </button>
      </div>
      <p className="mt-3 hud-label">Calidad</p>
      <div className="mt-1 grid grid-cols-5 gap-1" role="radiogroup" aria-label="Calidad del sueño">
        {SLEEP_QS.map((q) => (
          <button
            key={q}
            type="button"
            role="radio"
            aria-checked={log.sleepQ === q}
            aria-label={`${q}: ${SLEEP_Q_LABEL[q]}`}
            onClick={() => setSleepQ(log.sleepQ === q ? null : q)}
            className={`h-11 border text-sm font-bold tabular-nums ${log.sleepQ === q ? (q <= 2 ? 'border-alert bg-alert text-void' : q === 3 ? 'border-active bg-active text-void' : 'border-ok bg-ok text-void') : 'border-line text-dim'}`}
          >
            {q}
          </button>
        ))}
      </div>
      <p className="mt-1 text-center text-[0.625rem] font-bold uppercase tracking-[0.12em] text-dim">{log.sleepQ ? SLEEP_Q_LABEL[log.sleepQ] : 'Sin calificar'}</p>
      <div className="mt-3 border-t border-line pt-2">
        <div className="flex justify-between text-[0.625rem] uppercase tracking-[0.1em] text-dim" data-sleep-week={lvl}>
          <span>
            7 noches: <b className="text-ink tabular-nums">{w.avgH === null ? '—' : `${fmtH(w.avgH)} h`}</b>
            {w.avgQ !== null && <> · calidad <b className="text-ink tabular-nums">{dec(w.avgQ)}</b></>}
          </span>
          <span className="shrink-0 whitespace-nowrap pl-2">
            Deuda <b className={`tabular-nums ${w.debtH >= 5 ? 'text-alert' : 'text-ink'}`}>{w.avgH === null ? '—' : `${fmtH(w.debtH)} h`}</b>
          </span>
        </div>
        <div
          className="relative mt-2 flex h-14 items-end gap-1.5"
          role="img"
          aria-label={`Últimas 7 noches: ${w.list.map((n) => `${n.day.slice(8)}: ${fmtH(n.h)} h`).join(', ') || 'sin datos'}. Meta ${SLEEP_GOAL_H} h.`}
        >
          <span className="pointer-events-none absolute inset-x-0 border-t border-dashed border-dim" style={{ bottom: `${(SLEEP_GOAL_H / MAX_H) * 100}%` }} aria-hidden />
          {Array.from({ length: 7 }, (_, i) => {
            const n = w.list.find((x) => x.day === addDays(today, i - 6));
            return (
              <span key={i} className="flex h-full flex-1 items-end" aria-hidden>
                {n ? <span className={`w-full rounded-t-[3px] ${barTone(n.h)}`} style={{ height: `${(Math.min(MAX_H, n.h) / MAX_H) * 100}%` }} /> : <span className="h-px w-full bg-line" />}
              </span>
            );
          })}
        </div>
        <div className="mt-0.5 flex gap-1.5 text-center text-[0.5625rem] text-dim" aria-hidden>
          {Array.from({ length: 7 }, (_, i) => (
            <span key={i} className="flex-1">
              {WD[new Date(`${addDays(today, i - 6)}T12:00:00`).getDay()]}
            </span>
          ))}
        </div>
        <p className={`mt-2 text-[0.6875rem] font-bold uppercase leading-snug tracking-[0.08em] ${TONE[lvl]}`}>{SLEEP_LEVEL_TEXT[lvl]}</p>
      </div>
    </HudFrame>
  );
}
