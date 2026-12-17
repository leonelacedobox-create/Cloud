import { HudFrame } from '@/components/hud/HudFrame';
import { goalDistance, type GoalDistance } from '@/core/mission/distance';
import { useStore } from '@/core/storage/persisted';
import { lastOnOrBefore } from '@/core/time/byDate';
import { addDays, dayKey } from '@/core/time/dates';
import type { MissionView } from '@/state/mission';
import { settingsStore } from '@/state/settings';

const n1 = (v: number) => v.toLocaleString('es-AR', { minimumFractionDigits: 1, maximumFractionDigits: 1 });
const int = (v: number) => Math.round(v).toLocaleString('es-AR');
const signed = (v: number) => `${v > 0 ? '+' : v < 0 ? '−' : '±'}${n1(Math.abs(v))}`;

/** Regla de recorrido: inicio a la izquierda, meta a la derecha, hitos y la posición de hoy. */
function Ruler({ d, startKg, targetKg }: { d: GoalDistance; startKg: number; targetKg: number }) {
  const x = (p: number) => 6 + Math.min(1, Math.max(0, p)) * 288;
  const at = x(d.pos);
  return (
    <figure className="mt-3" aria-label={`Recorrido: ${Math.round(d.pct * 100)} % del camino, faltan ${n1(d.leftKg)} kg`}>
      <svg viewBox="0 0 300 30" className="h-8 w-full" aria-hidden="true" data-ruler={Math.round(d.pct * 100)}>
        {/* tramo hecho y tramo que falta: barras finas con extremos rectos */}
        <rect x={6} y={17} width={288} height={4} fill="var(--color-line)" />
        <rect x={6} y={17} width={Math.max(0, at - 6)} height={4} fill={d.done ? 'var(--color-ok)' : 'var(--color-active)'} />
        {d.ticks.map((t) => (
          <rect key={t.kg} x={x(t.pos) - 0.75} y={13} width={1.5} height={12} fill={t.passed ? 'var(--color-active)' : 'var(--color-mute)'} />
        ))}
        <rect x={4} y={11} width={2} height={16} fill="var(--color-dim)" />
        <rect x={294} y={11} width={2} height={16} fill="var(--color-ok)" />
        {/* hoy: triángulo sobre la regla con anillo del panel */}
        <path d={`M${at - 6} 3 L${at + 6} 3 L${at} 12 Z`} fill={d.gained ? 'var(--color-alert)' : 'var(--color-ink)'} stroke="var(--color-panel)" strokeWidth={2} />
      </svg>
      <figcaption className="mt-0.5 flex justify-between text-[0.5625rem] font-bold uppercase tracking-[0.12em] tabular-nums">
        <span className="text-dim">Inicio {n1(startKg)}</span>
        <span className="text-ink">{Math.round(d.pct * 100)} % recorrido</span>
        <span className="text-ok">Meta {n1(targetKg)}</span>
      </figcaption>
    </figure>
  );
}

function Cell({ k, v, unit, tone = 'text-ink', id }: { k: string; v: string; unit?: string; tone?: string; id: string }) {
  return (
    <div className="min-w-0 border border-line bg-void p-2" data-dist={id}>
      <dt className="text-[0.5625rem] uppercase tracking-[0.12em] text-dim">{k}</dt>
      <dd className={`mt-0.5 text-base font-bold leading-tight tabular-nums ${tone}`}>
        {v}
        {unit && <span className="ml-1 whitespace-nowrap text-[0.625rem] font-semibold text-dim">{unit}</span>}
      </dd>
    </div>
  );
}

/** Distancia al objetivo: kg que faltan, la regla del camino y lo que cuesta recorrer lo que queda. */
export function GoalDistanceCard({ m }: { m: MissionView }) {
  const { milestoneStep } = useStore(settingsStore);
  const today = dayKey();
  const weekAgo = lastOnOrBefore(m.weights, addDays(today, -7));
  const last = m.weights[m.weights.length - 1] ?? null;
  const d = goalDistance({
    startKg: m.profile.startWeight,
    currentKg: m.currentKg,
    targetKg: m.profile.targetWeight,
    today,
    deadline: m.profile.deadline,
    weekAgoKg: weekAgo?.kg ?? (m.weights.length ? m.profile.startWeight : null),
    lastWeighDay: last?.date ?? null,
    step: milestoneStep,
  });

  if (d.done) {
    return (
      <HudFrame label="Distancia al objetivo" accent="ok">
        <p className="text-3xl font-black uppercase tracking-[0.1em] text-ok" data-dist-done>
          Objetivo alcanzado
        </p>
        <p className="mt-1 text-xs uppercase tracking-[0.12em] text-dim">
          −{n1(d.lostKg)} kg desde el inicio. Ahora: sostenerlo.
        </p>
        <Ruler d={d} startKg={m.profile.startWeight} targetKg={m.profile.targetWeight} />
      </HudFrame>
    );
  }

  const paceTone = d.weekKg === null ? 'text-dim' : d.weekKg < -0.05 ? 'text-ok' : d.weekKg > 0.05 ? 'text-alert' : 'text-active';
  return (
    <HudFrame label="Distancia al objetivo" accent={d.gained ? 'alert' : 'active'}>
      <div className="flex flex-wrap items-end justify-between gap-x-3 gap-y-1">
        <p className="leading-none">
          <span className="text-[0.625rem] font-bold uppercase tracking-[0.2em] text-dim">Faltan</span>
          <span className={`ml-2 text-4xl font-bold tabular-nums ${d.gained ? 'text-alert' : 'text-active'}`} data-dist-left={d.leftKg}>
            {n1(d.leftKg)}
          </span>
          <span className="ml-1 text-sm font-bold text-dim">kg</span>
        </p>
        <p className="text-right text-[0.625rem] font-bold uppercase tracking-[0.15em]">
          <span className={d.lostKg > 0 ? 'text-ok' : d.lostKg < 0 ? 'text-alert' : 'text-dim'}>{signed(-d.lostKg)} kg</span>
          <span className="text-dim"> desde el inicio</span>
        </p>
      </div>

      <Ruler d={d} startKg={m.profile.startWeight} targetKg={m.profile.targetWeight} />

      <dl className="mt-3 grid grid-cols-2 gap-2">
        <Cell id="kcal" k="Déficit que falta" v={int(d.kcal)} unit="kcal" />
        <Cell id="km" k="En carrera" v={int(d.km)} unit="km" />
        <Cell id="runs" k="Salidas de 5 km" v={int(d.runs5k)} />
        <Cell id="gday" k={`Por día · ${d.daysLeft} d`} v={d.gPerDay === null ? '—' : int(d.gPerDay)} unit={d.gPerDay === null ? undefined : 'g'} tone={d.gPerDay !== null && d.gPerDay > 150 ? 'text-alert' : 'text-ink'} />
      </dl>

      <p className={`mt-3 text-xs font-bold uppercase leading-relaxed tracking-[0.1em] ${paceTone}`} data-dist-week>
        {d.weekKg === null
          ? 'Sin pesajes de hace una semana para medir el ritmo.'
          : d.weeksAtPace !== null
            ? `Esta semana ${signed(d.weekKg)} kg: a este ritmo, ${d.weeksAtPace} ${d.weeksAtPace === 1 ? 'semana' : 'semanas'} más.`
            : d.weekKg > 0.05
              ? `Esta semana ${signed(d.weekKg)} kg: vas para atrás. Cortá ya.`
              : `Esta semana ${signed(d.weekKg)} kg: estancado. Así no llegás.`}
      </p>
      {d.staleDays !== null && (
        <p className="mt-1 text-[0.625rem] font-bold uppercase tracking-[0.12em] text-active" data-dist-stale>
          Último pesaje hace {d.staleDays} días: la distancia puede estar vieja. Pesate.
        </p>
      )}
    </HudFrame>
  );
}
