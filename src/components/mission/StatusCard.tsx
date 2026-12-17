import { statusSummary } from '@/core/mission/statusCard';
import type { MissionView } from '@/state/mission';
import { dec, pct } from '@/core/format/number';

const n1 = (v: number) => dec(v);
const n2 = (v: number) => dec(v, 2);

/** Tarjeta de estado: peso actual, cuánto falta y el ritmo semanal exigido. Lo primero que se lee. */
export function StatusCard({ m }: { m: MissionView }) {
  const s = statusSummary(m.weights, m.profile.startWeight, m.profile.targetWeight, m.currentKg, m.plan.daysLeft);
  const behind = s.actualKgWeek !== null && s.leftKg > 0 && s.actualKgWeek < s.requiredKgWeek;
  return (
    <section aria-label="Tarjeta de estado" className="grid grid-cols-3 divide-x divide-line border border-line bg-panel">
      <div className="min-w-0 p-2.5">
        <p className="hud-label">Peso</p>
        <p className="whitespace-nowrap text-[1.375rem] font-black tabular-nums leading-tight">{n1(s.currentKg)}</p>
        <p className={`text-[0.625rem] font-bold tabular-nums ${s.lastDelta === null ? 'text-dim' : s.lastDelta > 0 ? 'text-alert' : s.lastDelta < 0 ? 'text-ok' : 'text-dim'}`}>
          {s.lastDelta === null ? 'kg' : `${s.lastDelta > 0 ? '+' : s.lastDelta < 0 ? '−' : '±'}${n1(Math.abs(s.lastDelta))} kg`}
        </p>
      </div>
      <div className="min-w-0 p-2.5">
        <p className="hud-label">Falta</p>
        <p className={`whitespace-nowrap text-[1.375rem] font-black tabular-nums leading-tight ${s.leftKg ? 'text-active' : 'text-ok'}`}>{s.leftKg ? n1(s.leftKg) : '✔'}</p>
        <p className="text-[0.625rem] tabular-nums text-dim">{pct(s.donePct)} hecho</p>
      </div>
      <div className="min-w-0 p-2.5">
        <p className="hud-label">Exigido</p>
        <p className={`whitespace-nowrap text-[1.375rem] font-black tabular-nums leading-tight ${s.aggressive ? 'text-alert' : 'text-ink'}`}>
          {s.requiredKgWeek === Infinity ? '∞' : s.requiredKgWeek ? `−${n2(s.requiredKgWeek)}` : '0'}
        </p>
        <p className={`text-[0.625rem] tabular-nums ${behind ? 'text-alert' : 'text-dim'}`}>
          kg/sem{s.actualKgWeek !== null && s.leftKg > 0 ? ` · real ${s.actualKgWeek > 0 ? '−' : '+'}${n2(Math.abs(s.actualKgWeek))}` : ''}
        </p>
      </div>
    </section>
  );
}
