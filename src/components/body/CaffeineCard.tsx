import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { BED_MAX_MG, DAILY_MAX_MG, PRESETS, activeMg, bedTs, cafLevel, cleanStimDays, cutoffTs, dayMg, type CafLevel } from '@/core/body/caffeine';
import { useStore } from '@/core/storage/persisted';
import { addDays, dayKey } from '@/core/time/dates';
import { useNow } from '@/core/time/useNow';
import { caffeineStore, deleteDose, logDose } from '@/state/caffeine';
import { notify } from '@/state/notify';
import { setSetting, settingsStore } from '@/state/settings';

const ACCENT: Record<CafLevel, 'line' | 'ok' | 'active' | 'alert'> = { none: 'line', ok: 'ok', high: 'active', over: 'alert' };
const TONE: Record<CafLevel, string> = { none: 'text-dim', ok: 'text-ok', high: 'text-active', over: 'text-alert' };
const hhmm = (ts: number) => new Date(ts).toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hour12: false });

function add(mg: number, label: string, stim?: boolean) {
  const r = logDose(mg, label, stim);
  if (!r) return;
  if (r.warning) notify({ tone: 'alert', title: `${label} · ${r.dose.mg} mg`, body: r.warning });
  else notify({ tone: 'active', title: `${label} · ${r.dose.mg} mg`, body: 'Anotado. Lo que entra, se cuenta.' });
}

/** Cafeína y estimulantes del día: total contra el tope, lo activo ahora y lo que llega a la cama. */
export function CaffeineCard() {
  const doses = useStore(caffeineStore);
  const { bedAt } = useStore(settingsStore);
  useNow(60_000); // redibuja cada minuto: lo activo baja solo
  const now = Date.now();
  const today = dayKey(new Date(now));
  const total = dayMg(doses, today);
  const lvl = cafLevel(total);
  const active = activeMg(doses, now);
  const bed = activeMg(doses, Math.max(now, bedTs(today, bedAt)));
  const cutoff = cutoffTs(today, bedAt, 100);
  const list = doses.filter((d) => d.date === today).sort((a, b) => a.ts - b.ts);
  const clean = cleanStimDays(doses, today, addDays);
  const [custom, setCustom] = useState('');
  const customMg = Number(custom);
  return (
    <HudFrame label="Cafeína y estimulantes" accent={bed > BED_MAX_MG ? 'alert' : ACCENT[lvl]}>
      <div className="flex items-end justify-between gap-3" data-caffeine={total}>
        <div>
          <span className="hud-label">Hoy</span>
          <p className={`text-4xl font-black leading-none tabular-nums ${TONE[lvl]}`}>
            {total}
            <span className="text-base font-bold text-dim"> / {DAILY_MAX_MG} mg</span>
          </p>
        </div>
        <dl className="text-right text-[0.625rem] uppercase tracking-[0.1em] text-dim">
          <div>
            <dt className="inline">Activa ahora </dt>
            <dd className="inline font-bold tabular-nums text-ink">{active} mg</dd>
          </div>
          <div data-caffeine-bed={bed}>
            <dt className="inline">A las {bedAt} </dt>
            <dd className={`inline font-bold tabular-nums ${bed > BED_MAX_MG ? 'text-alert' : 'text-ink'}`}>{bed} mg</dd>
          </div>
        </dl>
      </div>
      <div
        className="relative mt-2 h-2 bg-line"
        role="meter"
        aria-label="Cafeína de hoy contra el tope diario"
        aria-valuemin={0}
        aria-valuemax={DAILY_MAX_MG}
        aria-valuenow={Math.min(total, DAILY_MAX_MG)}
        aria-valuetext={`${total} de ${DAILY_MAX_MG} mg`}
      >
        <span className={`absolute inset-y-0 left-0 ${lvl === 'over' ? 'bg-alert' : lvl === 'high' ? 'bg-active' : 'bg-ok'}`} style={{ width: `${Math.min(100, (total / DAILY_MAX_MG) * 100)}%` }} />
      </div>
      <p className={`mt-2 text-[0.625rem] font-bold uppercase tracking-[0.1em] ${now > cutoff ? 'text-alert' : 'text-dim'}`}>
        {now > cutoff ? `Pasaste las ${hhmm(cutoff)}: un café ahora llega a la cama.` : `Último café antes de las ${hhmm(cutoff)} si te acostás a las ${bedAt}.`}
        {bed > BED_MAX_MG ? ` Vas a acostarte con ${bed} mg encima.` : ''}
      </p>
      <div className="mt-3 grid grid-cols-2 gap-1.5">
        {PRESETS.map((p) => (
          <button
            key={p.id}
            type="button"
            onClick={() => add(p.mg, p.label, p.stim)}
            className={`flex min-h-11 items-center justify-between gap-1 border px-2 text-left text-[0.6875rem] font-bold uppercase tracking-[0.06em] active:bg-void ${p.stim ? 'border-alert/60 text-alert' : 'border-line text-ink'}`}
          >
            <span className="min-w-0 truncate">{p.label}</span>
            <span className="shrink-0 tabular-nums text-dim">{p.mg}</span>
          </button>
        ))}
      </div>
      <form
        className="mt-1.5 flex gap-1.5"
        onSubmit={(e) => {
          e.preventDefault();
          if (customMg > 0) add(customMg, 'Otra');
          setCustom('');
        }}
      >
        <label className="sr-only" htmlFor="caf-mg">
          Miligramos de otra toma
        </label>
        <input
          id="caf-mg"
          inputMode="numeric"
          placeholder="Otra: mg"
          value={custom}
          onChange={(e) => setCustom(e.target.value.replace(/\D/g, '').slice(0, 4))}
          className="h-11 min-w-0 flex-1 border border-line bg-void px-2 text-sm tabular-nums text-ink placeholder:text-dim"
        />
        <button type="submit" disabled={!(customMg > 0 && customMg <= 1000)} className="h-11 border border-active px-3 text-[0.625rem] font-bold uppercase tracking-[0.1em] text-active disabled:border-line disabled:text-dim">
          Sumar
        </button>
      </form>
      {list.length > 0 && (
        <ul className="mt-3 flex flex-col border-t border-line text-[0.6875rem]" aria-label="Tomas de hoy">
          {list.map((d) => (
            <li key={d.id} className="flex min-h-10 items-center gap-2 border-b border-line last:border-b-0">
              <span className="w-11 tabular-nums text-dim">{hhmm(d.ts)}</span>
              <span className={`min-w-0 flex-1 truncate font-bold uppercase tracking-[0.06em] ${d.stim ? 'text-alert' : ''}`}>{d.label}</span>
              <span className="tabular-nums">{d.mg} mg</span>
              <button type="button" onClick={() => deleteDose(d.id)} aria-label={`Borrar ${d.label} de las ${hhmm(d.ts)}`} className="flex size-11 items-center justify-center text-dim">
                ×
              </button>
            </li>
          ))}
        </ul>
      )}
      <div className="mt-3 flex flex-wrap items-center justify-between gap-2 text-[0.625rem] uppercase tracking-[0.1em] text-dim">
        <label className="flex items-center gap-2">
          Me acuesto
          <input type="time" value={bedAt} onChange={(e) => /^\d{2}:\d{2}$/.test(e.target.value) && setSetting('bedAt', e.target.value)} className="h-11 border border-line bg-void px-1 text-xs text-ink" />
        </label>
        <span data-caffeine-clean={clean} className={doses.length ? '' : 'invisible'}>
          Sin estimulantes: <b className={clean >= 7 ? 'text-ok' : 'text-ink'}>{clean} d</b>
        </span>
      </div>
    </HudFrame>
  );
}
