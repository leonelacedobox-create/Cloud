import { useMemo } from 'react';
import { Changed } from '@/components/ui/Changed';
import { activeZones } from '@/core/body/pain';
import { dayMg, DAILY_MAX_MG } from '@/core/body/caffeine';
import { fmtSleepH, SLEEP_GOAL_H, SLEEP_Q_LABEL } from '@/core/body/sleep';
import { waterGoalMl } from '@/core/discipline/checklist';
import { TILE_LABEL, TILE_MODULE, type TileId } from '@/core/hud/tiles';
import { useStore } from '@/core/storage/persisted';
import { dayKey, fmtDay, weekStart } from '@/core/time/dates';
import { fitnessIndex } from '@/core/training/fitnessIndex';
import { caffeineStore } from '@/state/caffeine';
import { daysStore, getDay } from '@/state/days';
import { useDiscipline } from '@/state/ledger';
import { useLoadStatus } from '@/state/load';
import type { MissionView } from '@/state/mission';
import { painsStore } from '@/state/pains';
import { usePlanView } from '@/state/plan';
import { runsStore } from '@/state/runs';
import { settingsStore } from '@/state/settings';
import { strengthStore } from '@/state/strength';

type Tone = 'ok' | 'active' | 'alert' | 'dim';
const TONE: Record<Tone, string> = { ok: 'text-ok', active: 'text-active', alert: 'text-alert', dim: 'text-dim' };
const EDGE: Record<Tone, string> = { ok: 'border-l-ok', active: 'border-l-active', alert: 'border-l-alert', dim: 'border-l-line' };
interface Tile {
  value: string;
  unit?: string;
  sub: string;
  tone: Tone;
}
const n1 = (v: number) => v.toFixed(1).replace('.', ',');
const LOAD_SHORT = { building: 'Midiendo', low: 'Aflojando', ok: 'En zona', caution: 'Alta', overload: 'Sobrecarga' } as const;

/** Salta al módulo de la casilla (o a la tarjeta de misión). */
export function jumpTo(id: TileId) {
  const mod = TILE_MODULE[id];
  const el = document.getElementById(mod ? `hud-mod-${mod}` : 'hud-mission');
  if (!el || !el.firstElementChild) return false;
  el.scrollIntoView({ behavior: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth', block: 'start' });
  return true;
}

/** Tablero principal: las 4 casillas que elegiste, arriba de todo. */
export function PrimaryTiles({ m }: { m: MissionView }) {
  const st = useStore(settingsStore);
  const tiles = st.hudTiles;
  const today = dayKey();
  const d = useDiscipline(today);
  const days = useStore(daysStore);
  const runs = useStore(runsStore);
  const strength = useStore(strengthStore);
  const caffeine = useStore(caffeineStore);
  const pains = useStore(painsStore);
  const load = useLoadStatus(today);
  const plan = usePlanView(today);
  const wantsFit = tiles.includes('fitness');
  const fit = useMemo(() => (wantsFit ? fitnessIndex(runs, strength, today) : null), [wantsFit, runs, strength, today]);
  const log = getDay(days, today);

  const tile = (id: TileId): Tile => {
    switch (id) {
      case 'kcal': {
        const t = d?.todayVerdict;
        if (!t || t.status === 'void') return { value: '—', sub: 'sin límite', tone: 'dim' };
        const total = t.limit + t.burned;
        const left = Math.round(total - t.eaten);
        return { value: String(left), unit: 'kcal', sub: `de ${Math.round(total)}`, tone: left < 0 ? 'alert' : left < 200 ? 'active' : 'ok' };
      }
      case 'deviation': {
        const v = m.deviationKg;
        return { value: `${v > 0.05 ? '+' : v < -0.05 ? '−' : ''}${n1(Math.abs(v))}`, unit: 'kg', sub: v > 0.05 ? 'sobre la curva' : 'en la curva', tone: v > 0.05 ? 'alert' : 'ok' };
      }
      case 'weight':
        return { value: n1(m.currentKg), unit: 'kg', sub: m.weighedToday ? 'pesado hoy' : 'sin pesaje hoy', tone: m.weighedToday ? 'ok' : 'active' };
      case 'left': {
        const left = Math.max(0, m.currentKg - m.profile.targetWeight);
        const total = Math.max(0.1, m.profile.startWeight - m.profile.targetWeight);
        return left ? { value: n1(left), unit: 'kg', sub: `${Math.round(Math.min(100, Math.max(0, (1 - left / total) * 100)))}% hecho`, tone: 'active' } : { value: '✔', sub: 'objetivo', tone: 'ok' };
      }
      case 'streak': {
        const s = d?.streak;
        if (!s) return { value: '—', sub: '', tone: 'dim' };
        return { value: String(s.current), unit: s.current === 1 ? 'día' : 'días', sub: `mejor ${s.best}`, tone: s.current === 0 ? 'alert' : s.current >= s.best ? 'ok' : 'active' };
      }
      case 'kmWeek': {
        const from = weekStart(today);
        const km = runs.reduce((a, r) => a + (r.date >= from && r.date <= today ? r.distanceM : 0), 0) / 1000;
        const goal = plan?.kmPlan;
        return { value: n1(km), unit: 'km', sub: goal ? `de ${Math.round(goal)}` : 'esta semana', tone: goal ? (km >= goal * 0.8 ? 'ok' : 'active') : 'ok' };
      }
      case 'water': {
        const goal = waterGoalMl(m.currentKg);
        return { value: n1(log.waterMl / 1000), unit: 'L', sub: `de ${n1(goal / 1000)}`, tone: log.waterMl >= goal ? 'ok' : 'active' };
      }
      case 'steps': {
        const s = log.steps ?? 0;
        return { value: s ? s.toLocaleString('es-AR') : '0', sub: `meta ${st.stepGoal / 1000}k`, tone: s >= st.stepGoal ? 'ok' : s ? 'active' : 'dim' };
      }
      case 'sleep': {
        const h = log.sleepH;
        if (h === null) return { value: '—', sub: 'sin cargar', tone: 'alert' };
        return { value: fmtSleepH(h), unit: 'h', sub: log.sleepQ ? SLEEP_Q_LABEL[log.sleepQ] : 'anoche', tone: h >= SLEEP_GOAL_H ? 'ok' : h >= 6 ? 'active' : 'alert' };
      }
      case 'load':
        return {
          value: load.ratio === null ? '—' : load.ratio.toFixed(2).replace('.', ','),
          sub: load.noRest ? '7 días sin bajar' : LOAD_SHORT[load.level],
          tone: load.level === 'overload' || load.noRest ? 'alert' : load.level === 'ok' ? 'ok' : load.level === 'building' ? 'dim' : 'active',
        };
      case 'caffeine': {
        const mg = dayMg(caffeine, today);
        return { value: String(mg), unit: 'mg', sub: `de ${DAILY_MAX_MG}`, tone: mg > DAILY_MAX_MG ? 'alert' : mg > DAILY_MAX_MG * 0.75 ? 'active' : 'ok' };
      }
      case 'daysLeft':
        return { value: String(m.plan.daysLeft), unit: m.plan.daysLeft === 1 ? 'día' : 'días', sub: `al ${fmtDay(m.profile.deadline).slice(0, 5)}`, tone: m.plan.daysLeft < 7 ? 'alert' : 'active' };
      case 'pain': {
        const z = activeZones(pains, today)[0];
        return z ? { value: `${z.level}/10`, sub: z.name, tone: z.level >= 7 ? 'alert' : z.level >= 4 ? 'active' : 'dim' } : { value: 'OK', sub: 'sin dolores', tone: 'ok' };
      }
      case 'fitness':
        return fit?.index != null ? { value: String(fit.index), sub: 'vs 1.er mes', tone: fit.index >= 103 ? 'ok' : fit.index >= 98 ? 'active' : 'alert' } : { value: '—', sub: 'midiendo base', tone: 'dim' };
    }
  };

  return (
    <nav aria-label="Tablero principal" className="grid grid-cols-2 gap-2" data-tiles={tiles.join(',')}>
      {tiles.map((id) => {
        const t = tile(id);
        return (
          <button
            key={id}
            type="button"
            onClick={() => jumpTo(id)}
            data-tile={id}
            className={`flex min-h-[4.5rem] min-w-0 flex-col items-start justify-between border border-l-4 border-line bg-panel px-2.5 py-2 text-left transition-colors duration-500 active:bg-void ${EDGE[t.tone]}`}
          >
            <span className="hud-label truncate">{TILE_LABEL[id]}</span>
            <Changed value={t.value} className={`whitespace-nowrap text-2xl font-black leading-none tabular-nums transition-colors duration-500 ${TONE[t.tone]}`}>
              {t.value}
              {t.unit && <span className="ml-1 text-[0.625rem] font-bold uppercase tracking-[0.1em] text-dim">{t.unit}</span>}
            </Changed>
            <span className="max-w-full truncate text-[0.625rem] uppercase tracking-[0.08em] text-dim">{t.sub}</span>
          </button>
        );
      })}
    </nav>
  );
}
