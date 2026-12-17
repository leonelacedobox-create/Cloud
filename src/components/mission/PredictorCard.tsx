import { HudFrame } from '@/components/hud/HudFrame';
import { predictArrival, predictionTone, PREDICT_MIN_POINTS, PREDICT_MIN_SPAN, PREDICT_WINDOW, requiredKgWeek } from '@/core/mission/predict';
import { dayKey, fmtDay } from '@/core/time/dates';
import type { MissionView } from '@/state/mission';
import { PredictionDrift } from './PredictionDrift';
import { dec } from '@/core/format/number';

const kgw = (v: number) => `${v > 0 ? '+' : v < 0 ? '−' : ''}${dec(Math.abs(v), 2)} kg/sem`;
const plural = (n: number, s: string) => `${n} ${s}${n === 1 ? '' : 's'}`;

const TXT = { ok: 'text-ok', active: 'text-active', alert: 'text-alert' } as const;

/** Fecha real de llegada a la meta al ritmo de los últimos 7 días. */
export function PredictorCard({ m }: { m: MissionView }) {
  const today = dayKey();
  const p = predictArrival(m.weights, m.profile.targetWeight, m.profile.deadline, today);
  const tone = predictionTone(p);
  const needKg = p.kind === 'eta' || p.kind === 'stalled' ? p.smoothKg : m.currentKg;
  const need = -requiredKgWeek(needKg, m.profile.targetWeight, m.profile.deadline, today);

  return (
    <HudFrame label={`Predicción · ritmo ${PREDICT_WINDOW} días`} accent={tone}>
      {p.kind === 'done' && <p className="text-3xl font-black uppercase tracking-[0.1em] text-ok">✔ Meta alcanzada</p>}

      {p.kind === 'insufficient' && (
        <>
          <p className="text-3xl font-black uppercase tracking-[0.05em] text-active">Sin fecha</p>
          <p className="mt-2 text-xs uppercase leading-relaxed tracking-[0.1em] text-dim">
            Pesate al menos {PREDICT_MIN_POINTS} veces en {PREDICT_MIN_SPAN} días distintos de la última semana. Tenés {plural(p.points, 'pesaje')}
            {p.points > 1 ? ` en ${plural(p.span + 1, 'día')}` : ''}.
          </p>
        </>
      )}

      {p.kind === 'stalled' && (
        <>
          <p className="text-3xl font-black uppercase tracking-[0.05em] text-alert">Nunca</p>
          <p className="mt-2 text-xs font-bold uppercase leading-relaxed tracking-[0.1em] text-alert">
            Estancado: {kgw(p.rateKgWeek)} en 7 días. Así no llegás. Recortá y corré.
          </p>
        </>
      )}

      {p.kind === 'eta' && (
        <>
          <p className="hud-label">Llegás a {m.profile.targetWeight} kg el</p>
          <p className={`text-[min(2.25rem,10vw)] font-bold leading-tight tabular-nums ${TXT[tone]}`}>{p.beyond ? '+3 años' : fmtDay(p.date)}</p>
          <p className={`text-xs font-bold uppercase tracking-[0.12em] ${TXT[tone]}`}>
            {p.beyond
              ? '▲ A este ritmo no tiene sentido. Cambiá algo hoy.'
              : p.vsDeadline > 0
                ? `▲ ${plural(p.vsDeadline, 'día')} tarde`
                : p.vsDeadline < 0
                  ? `▼ ${plural(-p.vsDeadline, 'día')} antes del límite`
                  : '■ Justo en el límite'}
            <span className="font-normal text-dim"> · en {plural(p.days, 'día')}</span>
          </p>
          {!p.beyond && (
            <p className="mt-1 text-[0.625rem] uppercase tracking-[0.12em] text-dim">
              Rango: {fmtDay(p.early).slice(0, 5)} – {p.late ? fmtDay(p.late).slice(0, 5) : 'sin fecha (ritmo inestable)'}
            </p>
          )}
        </>
      )}

      {(p.kind === 'eta' || p.kind === 'stalled') && (
        <>
          <dl className="mt-3 grid grid-cols-2 gap-2 border-t border-line pt-3">
            <div>
              <dt className="hud-label">Ritmo real</dt>
              <dd className={`text-lg font-bold tabular-nums ${p.rateKgWeek <= need ? 'text-ok' : 'text-alert'}`}>{kgw(p.rateKgWeek)}</dd>
            </div>
            <div>
              <dt className="hud-label">Necesario</dt>
              <dd className="text-lg font-bold tabular-nums text-ink">{Number.isFinite(need) ? kgw(need) : '—'}</dd>
            </div>
          </dl>
          <p className="mt-2 text-[0.5625rem] uppercase tracking-[0.12em] text-dim">
            Peso suavizado hoy: {dec(p.smoothKg)} kg (recta de 7 días, sin ruido de balanza)
          </p>
        </>
      )}
      {p.kind !== 'done' && <PredictionDrift weights={m.weights} targetKg={m.profile.targetWeight} deadline={m.profile.deadline} today={today} />}
    </HudFrame>
  );
}
