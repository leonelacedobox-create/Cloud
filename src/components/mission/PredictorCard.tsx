import { HudFrame } from '@/components/hud/HudFrame';
import { predictArrival, PREDICT_MIN_POINTS, PREDICT_MIN_SPAN, PREDICT_WINDOW, requiredKgWeek, type Prediction } from '@/core/mission/predict';
import { dayKey, fmtDay } from '@/core/time/dates';
import type { MissionView } from '@/state/mission';
import { PredictionDrift } from './PredictionDrift';

const kgw = (v: number) => `${v > 0 ? '+' : v < 0 ? '−' : ''}${Math.abs(v).toFixed(2)} kg/sem`;
const plural = (n: number, s: string) => `${n} ${s}${n === 1 ? '' : 's'}`;

/** Tono por llegada: antes/en el límite = verde, hasta 2 días = ámbar, tarde = rojo. */
function toneOf(p: Prediction): 'ok' | 'active' | 'alert' {
  if (p.kind === 'done') return 'ok';
  if (p.kind === 'stalled') return 'alert';
  if (p.kind !== 'eta') return 'active';
  if (p.beyond || p.vsDeadline > 2) return 'alert';
  return p.vsDeadline <= 0 ? 'ok' : 'active';
}
const TXT = { ok: 'text-ok', active: 'text-active', alert: 'text-alert' } as const;

/** Fecha real de llegada a la meta al ritmo de los últimos 7 días. */
export function PredictorCard({ m }: { m: MissionView }) {
  const today = dayKey();
  const p = predictArrival(m.weights, m.profile.targetWeight, m.profile.deadline, today);
  const tone = toneOf(p);
  const needKg = p.kind === 'eta' || p.kind === 'stalled' ? p.smoothKg : m.currentKg;
  const need = -requiredKgWeek(needKg, m.profile.targetWeight, m.profile.deadline, today);

  return (
    <HudFrame label={`Predicción · ritmo ${PREDICT_WINDOW} días`} accent={tone}>
      {p.kind === 'done' && <p className="text-3xl font-black uppercase tracking-[0.1em] text-ok">✔ Meta alcanzada</p>}

      {p.kind === 'insufficient' && (
        <>
          <p className="text-3xl font-black uppercase tracking-[0.05em] text-active">Sin fecha</p>
          <p className="mt-2 text-[11px] uppercase leading-relaxed tracking-[0.1em] text-dim">
            Pesate al menos {PREDICT_MIN_POINTS} veces en {PREDICT_MIN_SPAN} días distintos de la última semana. Tenés {plural(p.points, 'pesaje')}
            {p.points > 1 ? ` en ${plural(p.span + 1, 'día')}` : ''}.
          </p>
        </>
      )}

      {p.kind === 'stalled' && (
        <>
          <p className="text-3xl font-black uppercase tracking-[0.05em] text-alert">Nunca</p>
          <p className="mt-2 text-[11px] font-bold uppercase leading-relaxed tracking-[0.1em] text-alert">
            Estancado: {kgw(p.rateKgWeek)} en 7 días. Así no llegás. Recortá y corré.
          </p>
        </>
      )}

      {p.kind === 'eta' && (
        <>
          <p className="hud-label">Llegás a {m.profile.targetWeight} kg el</p>
          <p className={`text-4xl font-bold leading-tight tabular-nums ${TXT[tone]}`}>{p.beyond ? '+3 años' : fmtDay(p.date)}</p>
          <p className={`text-[11px] font-bold uppercase tracking-[0.12em] ${TXT[tone]}`}>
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
            <p className="mt-1 text-[10px] uppercase tracking-[0.12em] text-dim">
              Rango: {fmtDay(p.early).slice(0, 5)} – {p.late ? fmtDay(p.late).slice(0, 5) : 'sin fecha (ritmo inestable)'}
            </p>
          )}
        </>
      )}

      {(p.kind === 'eta' || p.kind === 'stalled') && (
        <dl className="mt-3 grid grid-cols-2 gap-2 border-t border-line pt-3">
          <div>
            <dt className="hud-label">Ritmo real</dt>
            <dd className={`text-lg font-bold tabular-nums ${p.rateKgWeek <= need ? 'text-ok' : 'text-alert'}`}>{kgw(p.rateKgWeek)}</dd>
          </div>
          <div>
            <dt className="hud-label">Necesario</dt>
            <dd className="text-lg font-bold tabular-nums text-ink">{Number.isFinite(need) ? kgw(need) : '—'}</dd>
          </div>
          <p className="col-span-2 text-[9px] uppercase tracking-[0.12em] text-mute">Peso suavizado hoy: {p.smoothKg.toFixed(1)} kg (recta de 7 días, sin ruido de balanza)</p>
        </dl>
      )}
      {p.kind !== 'done' && <PredictionDrift weights={m.weights} targetKg={m.profile.targetWeight} deadline={m.profile.deadline} today={today} />}
    </HudFrame>
  );
}
