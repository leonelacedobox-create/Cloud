import { useEffect, useRef } from 'react';
import { createPortal } from 'react-dom';
import { useModal } from '@/components/ui/useModal';
import { beep } from '@/core/audio/beep';
import { CRAVING_KCAL, CRAVING_MS, cravingCost, cravingStats, warningAt } from '@/core/discipline/craving';
import { fmtDuration } from '@/core/run/format';
import { useStore } from '@/core/storage/persisted';
import { dayKey, daysBetween } from '@/core/time/dates';
import { useNow } from '@/core/time/useNow';
import { abortCraving, cravingsStore, endCraving } from '@/state/cravings';
import { addWater } from '@/state/days';
import { useDiscipline } from '@/state/ledger';
import { useMission } from '@/state/mission';
import { photosStore } from '@/state/photos';
import { phrasesStore, poolFor } from '@/state/phrases';
import { setTab } from '@/state/ui';
import { buzz } from '@/state/feedback';
import { dec, int } from '@/core/format/number';

/** Protocolo anti-antojo: 5 minutos de cuenta regresiva a pantalla completa con datos que duelen. */
export function CravingOverlay() {
  const { active, log } = useStore(cravingsStore);
  if (!active) return null;
  return createPortal(<Protocol start={active} log={log} />, document.body);
}

function Protocol({ start, log }: { start: number; log: ReturnType<typeof cravingsStore.get>['log'] }) {
  const now = useNow(250);
  const m = useMission();
  const d = useDiscipline();
  const { day1 } = useStore(photosStore);
  const phrases = useStore(phrasesStore);
  const elapsed = Math.max(0, now.getTime() - start);
  const left = Math.max(0, CRAVING_MS - elapsed);
  const done = left === 0;
  const fired = useRef(false);
  const root = useRef<HTMLDivElement>(null);
  useModal(root);

  useEffect(() => {
    if (done && !fired.current) {
      fired.current = true;
      beep(1320, 200, 3, 120);
      buzz('craving');
    }
  }, [done]);

  const kg = m?.currentKg ?? 80;
  const cost = cravingCost(CRAVING_KCAL, kg);
  const st = cravingStats(log);
  const t = d?.todayVerdict;
  const avail = t && t.limit ? Math.round(t.limit + t.burned - t.eaten) : null;
  const daysLeft = m ? Math.max(0, daysBetween(dayKey(), m.profile.deadline)) : null;
  const remaining = m ? Math.max(0, m.currentKg - m.profile.targetWeight) : null;
  const frac = elapsed / CRAVING_MS;

  return (
    <div ref={root} tabIndex={-1} className="fixed inset-0 z-[60] flex flex-col overflow-y-auto bg-void px-4 pb-safe pt-safe outline-none" role="dialog" aria-modal="true" aria-label="Protocolo anti-antojo">
      <div className="flex items-center justify-between py-3">
        <p className="flex items-center gap-2 text-[0.6875rem] font-black uppercase tracking-[0.25em] text-alert">
          <span className="size-2 animate-blink bg-alert" aria-hidden /> Protocolo anti-antojo
        </p>
        {!done && (
          <button type="button" onClick={abortCraving} className="min-h-11 px-2 text-[0.625rem] uppercase tracking-[0.2em] text-dim">
            Abortar
          </button>
        )}
      </div>

      <div className={`border-2 p-4 text-center ${done ? 'border-ok' : 'border-alert'}`} role="timer">
        <p className={`text-8xl font-black leading-none tabular-nums ${done ? 'text-ok' : 'text-alert'}`}>{fmtDuration(left + (done ? 0 : 999))}</p>
        <div className="mt-4 h-2 bg-line">
          <div className={`h-full ${done ? 'bg-ok' : 'bg-alert'}`} style={{ width: `${Math.min(1, frac) * 100}%` }} />
        </div>
        <p className="mt-4 min-h-12 text-base font-bold uppercase leading-snug tracking-[0.06em] text-ink" aria-live="polite">
          {done ? 'Sobreviviste. El impulso pasó. Vos seguís.' : warningAt(elapsed, log.length, poolFor(phrases, 'craving'))}
        </p>
      </div>

      <dl className="mt-4 grid grid-cols-2 gap-2">
        <Stat label="Ese antojo (~500 kcal)" value={`${dec(cost.km)} km`} sub={`${int(cost.minutes)} min corriendo`} alert />
        <Stat label="Disponible hoy" value={avail === null ? '—' : `${int(avail)} kcal`} sub={avail !== null && avail < CRAVING_KCAL ? 'No te alcanza' : 'No lo gastes acá'} alert={avail !== null && avail < CRAVING_KCAL} />
        <Stat label="Racha actual" value={`${d?.streak.current ?? 0} días`} sub="La perdés si cedés" />
        <Stat label="Faltan" value={remaining === null ? '—' : `${dec(remaining)} kg`} sub={daysLeft === null ? '' : `${daysLeft} días al límite`} />
        <Stat label="Antojos resistidos" value={String(st.resisted)} sub={`Racha ${st.streak} · cedidos ${st.gave}`} />
        {day1 ? (
          <div className="row-span-1 border border-line bg-panel p-2">
            <p className="hud-label">Tu día 1</p>
            <img src={day1.dataUrl} alt="Foto del día 1" className="mt-1 h-20 w-full object-cover grayscale" />
          </div>
        ) : (
          <Stat label="Peso de arranque" value={m ? `${dec(m.profile.startWeight)} kg` : '—'} sub="¿Querés volver ahí?" />
        )}
      </dl>

      {done ? (
        <div className="mt-4 grid grid-cols-2 gap-2 pb-4">
          <button type="button" onClick={() => endCraving('resisted')} className="min-h-16 bg-ok text-sm font-black uppercase tracking-[0.2em] text-void">
            ✔ Resistí
          </button>
          <button type="button" onClick={() => (endCraving('gave'), setTab('hud'))} className="min-h-16 border-2 border-alert text-sm font-black uppercase tracking-[0.2em] text-alert">
            ✘ Cedí
          </button>
          <p className="col-span-2 text-center text-xs uppercase tracking-[0.15em] text-dim">Si cediste, registralo en el presupuesto. Sin mentir.</p>
        </div>
      ) : (
        <div className="mt-4 grid grid-cols-2 gap-2 pb-4">
          <button type="button" onClick={() => (addWater(500), buzz('water'))} className="min-h-14 border border-water-lite text-[0.6875rem] font-bold uppercase tracking-[0.15em] text-water-lite active:bg-water-lite active:text-void">
            Tomar 500 ml ya
          </button>
          <button type="button" onClick={() => (endCraving('resisted'), setTab('run'))} className="min-h-14 border border-active text-[0.6875rem] font-bold uppercase tracking-[0.15em] text-active">
            Salir a correr
          </button>
          <button type="button" onClick={() => (endCraving('gave'), setTab('hud'))} className="col-span-2 min-h-11 text-[0.625rem] uppercase tracking-[0.2em] text-dim">
            Cedí igual (se registra)
          </button>
        </div>
      )}
    </div>
  );
}

function Stat({ label, value, sub, alert = false }: { label: string; value: string; sub: string; alert?: boolean }) {
  return (
    <div className={`border bg-panel p-2.5 ${alert ? 'border-alert/60' : 'border-line'}`}>
      <dt className="hud-label">{label}</dt>
      <dd className={`text-xl font-bold tabular-nums ${alert ? 'text-alert' : 'text-ink'}`}>{value}</dd>
      {sub && <dd className="text-[0.5625rem] uppercase tracking-[0.12em] text-dim">{sub}</dd>}
    </div>
  );
}
