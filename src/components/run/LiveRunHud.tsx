import { useMemo, type ReactNode } from 'react';
import { kcalFromTrack } from '@/core/run/calories';
import { avgPace, elapsedMs } from '@/core/run/engine';
import { paceDiff, paceVerdict } from '@/core/run/paceTarget';
import { countdown } from '@/core/run/countdown';
import { gpsQuality } from '@/core/run/persist';
import { lastKmTrend, rollingPace } from '@/core/run/lastKm';
import { useStore } from '@/core/storage/persisted';
import { settingsStore } from '@/state/settings';
import { elevation } from '@/core/run/elevation';
import { SMOOTH_TAU_FAST_MS, SMOOTH_TAU_MS, smoothPace } from '@/core/run/smoothPace';
import { fmtDuration, fmtKm, fmtPace, fmtSpeed, speedUnitLabel } from '@/core/run/format';
import { useReadable } from '@/core/store/store';
import { useNow } from '@/core/time/useNow';
import { gpsStore, type GpsStatus } from '@/state/gps';
import { useMission } from '@/state/mission';
import { recoveredStore, runStore } from '@/state/run';
import { fmtDelta, ghostDeltaS } from '@/core/run/ghost';
import { GoalProgressBar } from './GoalProgressBar';
import { VsLastLine } from './VsLastLine';
import { BatteryTag } from './PowerLine';
import { SignalBars } from './GpsSignal';
import { int, pct } from '@/core/format/number';

/**
 * `fit`: además del tope por alto (--big), el número entra a lo ancho de su celda sin partirse: `cq` es el % del
 * ancho del panel que ocupa la celda y `reserve` los px de unidad y separación. Fuente monoespaciada: 0,58 em por
 * carácter con tracking-tight.
 */
type Fit = { cq: number; reserve: number };
function Big({ label, value, unit, tone = 'text-ink', size, sub, attrs, fit }: { label: string; value: string; unit?: string; tone?: string; size: string; sub?: ReactNode; attrs?: Record<string, string>; fit?: Fit }) {
  const style = fit ? { fontSize: `min(var(--big), calc((${fit.cq}cqw - ${fit.reserve}px) / ${(Math.max(3, value.length) * 0.58).toFixed(2)}))` } : undefined;
  return (
    <div className="flex min-w-0 flex-col" {...attrs}>
      <span className="hud-label">{label}</span>
      <span className={`whitespace-nowrap font-bold leading-none tabular-nums tracking-tight ${size} ${tone}`} style={style}>
        {value}
        {unit && <span className="ml-1 text-xs font-semibold text-dim">{unit}</span>}
      </span>
      {sub}
    </div>
  );
}

/** Corte por causa: permiso quitado o ubicación apagada se arreglan en el teléfono (al volver, el GPS se rearma solo). */
const LOST_TEXT: Partial<Record<GpsStatus, string>> = { denied: 'Permiso de ubicación quitado', unavailable: 'Ubicación del teléfono apagada' };

const FIT_FULL: Fit = { cq: 100, reserve: 26 };
const FIT_HALF: Fit = { cq: 50, reserve: 8 };
const FIT_HALF_UNIT: Fit = { cq: 50, reserve: 36 };

/** «hace 12 s», «hace 4 min», «hace 2 h». */
const ago = (ms: number) => {
  const s = Math.max(0, Math.round(ms / 1000));
  return s < 60 ? `hace ${s} s` : s < 3600 ? `hace ${int(s / 60)} min` : `hace ${int(s / 3600)} h`;
};

const VERDICT_TONE = { ahead: 'text-ok', on: 'text-ok', behind: 'text-alert' } as const;

/** Números gigantes para leer al sol y en movimiento. Escalan con el alto de pantalla. */
/**
 * `maxAccM`: precisión desde la que la lectura no suma (30 m; 35 m en evacuación).
 * `lean`: en pantallas bajas se pliega la fila de promedios (en evacuación manda el HUD de persecución).
 */
export function LiveRunHud({ compact = false, maxAccM = 30, lean = false }: { compact?: boolean; maxAccM?: number; lean?: boolean }) {
  const s = useReadable(runStore);
  const gps = useReadable(gpsStore);
  const eco = useStore(settingsStore).eco;
  const now = useNow(eco ? 2000 : 500).getTime();
  const el = elapsedMs(s, now);
  const paused = s.status === 'paused';
  const kg = useMission()?.currentKg ?? 80;
  const kcal = useMemo(() => kcalFromTrack(s.points, kg), [s.points, kg]); // recorre toda la ruta: no en cada tic del reloj
  const recovered = useReadable(recoveredStore);
  const lostSignal = s.status === 'running' && (!gps.last || now - gps.last.t > 15_000 || gps.last.acc > maxAccM || gps.status === 'denied' || gps.status === 'unavailable');
  const elev = useMemo(() => elevation(s.points), [s.points]);
  // Sólo cambia con cada lectura aceptada, no con el reloj. Sin señal no se muestra un ritmo congelado.
  const pace = useMemo(() => smoothPace(s.points, compact ? SMOOTH_TAU_FAST_MS : SMOOTH_TAU_MS), [s.points, compact]);
  const shown = s.status === 'running' && !lostSignal ? pace : null;
  const pv = paceVerdict(shown, s.targetPaceS);
  const q = gpsQuality(s);
  const lastKm = useMemo(() => rollingPace(s.points), [s.points]);
  const avg = avgPace(s.distanceM, el);
  const lkTrend = lastKmTrend(lastKm, avg);
  const { countdown: cdOn, speedUnit: unit } = useStore(settingsStore);
  // Llegada: con el ritmo suavizado si hay; si no, con el promedio.
  const cd = cdOn && s.goal?.type === 'distance' ? countdown(s.goal.value, s.distanceM, shown ?? avgPace(s.distanceM, el)) : null;

  return (
    <section className={`@container shrink-0 border bg-panel p-3 ${paused ? 'border-active' : 'border-line'}`}>
      <div className="mb-1 flex items-center justify-between">
        <span className={`text-xs font-bold uppercase tracking-[0.3em] ${paused ? 'animate-blink text-active' : 'text-ok'}`}>
          ■ {paused ? (s.autoPaused ? 'Auto-pausa' : 'Pausa') : 'En carrera'}
        </span>
        <span className="flex items-center gap-2 text-[0.625rem] text-dim">
          <BatteryTag />
          {elev && <span className="font-bold text-active" aria-label={`Desnivel positivo ${elev.gainM} metros`}>▲+{elev.gainM}m</span>}
          ±{gps.last ? Math.round(gps.last.acc) : '--'}m <SignalBars acc={gps.last?.acc ?? null} />
        </span>
      </div>
      {recovered && paused && (
        <div className="mb-2 border border-active p-2 text-xs font-bold uppercase leading-relaxed tracking-[0.12em] text-active" data-recovered>
          <p>Carrera recuperada tras un cierre · {fmtKm(s.distanceM)} km · {fmtDuration(el)}</p>
          <p className="mt-1 font-normal text-ink">
            {recovered.savedAt !== null ? `Último guardado ${ago(recovered.at - recovered.savedAt)}: ` : ''}lo corrido después no se cuenta. Reanudá o finalizá
            para guardarla.
          </p>
        </div>
      )}
      {lostSignal && (
        <p className="mb-2 animate-blink bg-alert p-2 text-center text-xs font-black uppercase tracking-[0.12em] text-void" role="alert">
          ⚠ {LOST_TEXT[gps.status] ?? 'Señal GPS perdida'} · la distancia no suma
        </p>
      )}
      {s.goal && <GoalProgressBar goal={s.goal} distanceM={s.distanceM} elapsedMs={el} kcal={kcal} pctOnly={!!cd && !cd.done} />}
      {cd && !cd.done ? (
        <Big
          label={`Faltan · llevás ${fmtKm(s.distanceM)} km`}
          value={fmtKm(cd.remainingM)}
          unit="KM"
          size={compact ? 'text-4xl' : 'text-[clamp(3.5rem,13dvh,7rem)] short:text-[clamp(3rem,12dvh,7rem)] [--big:clamp(3.5rem,13dvh,7rem)] short:[--big:clamp(3rem,12dvh,7rem)]'}
          fit={compact ? undefined : FIT_FULL}
          tone={paused ? 'text-active' : cd.remainingM <= 200 ? 'text-ok' : 'text-ink'}
          attrs={{ 'data-countdown': String(Math.round(cd.remainingM)) }}
          sub={
            cd.etaMs !== null && !paused ? (
              <span className="mt-1 text-[0.625rem] font-bold uppercase tracking-[0.15em] text-dim">
                Llegás en {fmtDuration(cd.etaMs)} · {new Date(now + cd.etaMs).toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hour12: false })}
              </span>
            ) : undefined
          }
        />
      ) : (
        <Big label="Distancia" value={fmtKm(s.distanceM)} unit="KM" size={compact ? 'text-4xl' : 'text-[clamp(3.5rem,13dvh,7rem)] short:text-[clamp(3rem,12dvh,7rem)] [--big:clamp(3.5rem,13dvh,7rem)] short:[--big:clamp(3rem,12dvh,7rem)]'} fit={compact ? undefined : FIT_FULL} tone={paused ? 'text-active' : 'text-ink'} />
      )}
      <div className="mt-3 grid grid-cols-2 gap-3 border-t border-line pt-3">
        <Big label={s.startedAt !== null && now - s.startedAt - el > 5000 ? `Tiempo · total ${fmtDuration(now - s.startedAt)}` : 'Tiempo'} value={fmtDuration(el)} size={compact ? 'text-2xl' : 'text-[clamp(2rem,6.5dvh,3rem)] [--big:clamp(2rem,6.5dvh,3rem)]'} fit={compact ? undefined : FIT_HALF} />
        <Big
          label={`${unit === 'kmh' ? 'Velocidad' : 'Ritmo'}${s.targetPaceS !== null ? ` · obj ${fmtSpeed(s.targetPaceS, unit)}` : unit === 'kmh' ? '' : ' actual'}`}
          value={fmtSpeed(shown, unit)}
          unit={speedUnitLabel(unit)}
          size={compact ? 'text-2xl' : 'text-[clamp(2rem,6.5dvh,3rem)] [--big:clamp(2rem,6.5dvh,3rem)]'}
          fit={compact ? undefined : FIT_HALF_UNIT}
          tone={pv ? VERDICT_TONE[pv] : 'text-active'}
          attrs={{ 'data-pace': pv ?? 'none' }}
          sub={
            pv && shown !== null && s.targetPaceS !== null ? (
              <span className={`mt-1 text-[0.625rem] font-bold uppercase tracking-[0.15em] ${VERDICT_TONE[pv]}`}>
                {pv === 'behind' ? `▼ ${paceDiff(shown, s.targetPaceS)} s lento · apretá` : pv === 'ahead' ? `▲ ${-paceDiff(shown, s.targetPaceS)} s rápido` : '■ en ritmo'}
              </span>
            ) : undefined
          }
        />
      </div>
      {s.targetPaceS !== null && s.distanceM >= 50 && <GhostLine delta={ghostDeltaS(s.distanceM, el, s.targetPaceS)} pace={s.targetPaceS} />}
      {!s.intervals && (lean ? <div className="short:hidden"><VsLastLine distanceM={s.distanceM} elapsedMs={el} /></div> : <VsLastLine distanceM={s.distanceM} elapsedMs={el} />)}
      <div className={`mt-3 grid grid-cols-4 gap-2 border-t border-line pt-2 ${lean ? 'short:hidden' : ''}`}>
        <Big label="Prom." value={fmtSpeed(avg, unit)} size="text-xl" />
        <Big
          label="Últ. km"
          value={fmtSpeed(lastKm, unit)}
          size="text-xl"
          tone={lkTrend === 'slower' ? 'text-alert' : lkTrend === 'faster' ? 'text-ok' : 'text-ink'}
          attrs={{ 'data-lastkm': lkTrend ?? 'none', title: 'Ritmo de los últimos 1000 m' }}
        />
        <Big label="Kcal" value={String(Math.round(kcal))} size="text-xl" tone="text-ok" />
        <Big
          label="GPS ok"
          value={q === null ? '--' : pct(q)}
          size="text-xl"
          tone={q === null || q >= 90 ? 'text-dim' : q >= 70 ? 'text-active' : 'text-alert'}
          attrs={{ title: `${s.points.length} lecturas aceptadas, ${s.rejected.accuracy + s.rejected.speed + s.rejected.stale} descartadas` }}
        />
      </div>
    </section>
  );
}

/** Liebre: −15 S (adelante, verde) / +20 S (atrás, rojo). */
function GhostLine({ delta, pace }: { delta: number; pace: number }) {
  const ahead = delta <= 0;
  return (
    <div className={`mt-3 flex items-center justify-between border-l-4 bg-void px-3 py-2 ${ahead ? 'border-ok' : 'border-alert'}`}>
      <span className="hud-label">Liebre {fmtPace(pace)}/km</span>
      <span className={`text-2xl font-bold tabular-nums ${ahead ? 'text-ok' : 'text-alert'}`}>
        {fmtDelta(delta)} <span className="text-[0.625rem] tracking-[0.2em]">{ahead ? 'ADELANTE' : 'ATRÁS'}</span>
      </span>
    </div>
  );
}
