import { HudFrame } from '@/components/hud/HudFrame';
import { monthKm } from '@/core/run/monthKm';
import { yearKm } from '@/core/run/yearKm';
import { useStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import { runsStore } from '@/state/runs';

const MONTHS = ['enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio', 'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre'];

/** Km del mes: contra la meta, contra el mes pasado al mismo día y a dónde llegás a este ritmo. */
export function MonthKmCard() {
  const runs = useStore(runsStore);
  const today = dayKey();
  const k = monthKm(runs, today);
  const yk = yearKm(runs, today);
  const yDiff = yk.total - yk.prevToDate;
  const mi = Number(today.slice(5, 7)) - 1;
  const prevName = MONTHS[(mi + 11) % 12]!;
  const diff = k.km - k.prevToDate;
  const met = k.km >= k.target;
  const onTrack = k.projected >= k.target;
  const max = Math.max(1, ...k.daily);
  const pct = (v: number) => `${Math.min(100, (v / Math.max(k.target, k.projected, k.km, 1)) * 100)}%`;
  return (
    <HudFrame label={`Km del mes · ${MONTHS[mi]}`} accent={met ? 'ok' : onTrack ? 'active' : 'alert'}>
      <div className="flex flex-wrap items-end justify-between gap-2" data-monthkm>
        <p className="whitespace-nowrap text-[2rem] font-bold leading-none tabular-nums">
          {k.km.toFixed(1)}
          <span className="ml-1 text-xs text-dim">/ {k.target} KM</span>
        </p>
        <p className={`ml-auto text-right text-xs font-bold uppercase tracking-[0.1em] ${diff >= 0 ? 'text-ok' : 'text-alert'}`}>
          {diff >= 0 ? '▲ +' : '▼ −'}
          {Math.abs(diff).toFixed(1)} km
          <span className="block text-[0.625rem] font-normal text-dim">vs {prevName} al día {k.day}</span>
        </p>
      </div>
      <div className="relative mt-3 h-3 border border-line bg-void" role="img" aria-label={`${k.km.toFixed(1)} de ${k.target} km; proyección ${k.projected.toFixed(0)} km`}>
        <div className={`h-full ${met ? 'bg-ok' : 'bg-active'}`} style={{ width: pct(k.km) }} />
        <span className="absolute inset-y-[-3px] w-0.5 bg-ink" style={{ left: pct(k.target) }} aria-hidden />
        {!met && <span className={`absolute inset-y-0 w-0.5 ${onTrack ? 'bg-ok' : 'bg-alert'}`} style={{ left: pct(k.projected) }} aria-hidden />}
      </div>
      <div className="mt-3 flex h-10 items-end gap-px" aria-hidden>
        {k.daily.map((v, i) => (
          <span
            key={i}
            className={`min-w-0 flex-1 ${i + 1 === k.day ? 'outline outline-1 outline-ink' : ''} ${v > 0 ? 'bg-active' : i + 1 > k.day ? 'bg-transparent' : 'bg-line'}`}
            style={{ height: v > 0 ? `${Math.max(12, (v / max) * 100)}%` : '8%' }}
          />
        ))}
      </div>
      <p className="mt-2 text-xs uppercase leading-relaxed tracking-[0.1em] text-dim">
        {k.runs} carrera{k.runs === 1 ? '' : 's'} · {Math.round(k.kcal)} kcal · a este ritmo cerrás en{' '}
        <span className={`font-bold ${onTrack ? 'text-ok' : 'text-alert'}`}>{k.projected.toFixed(0)} km</span>
        {met ? <span className="block font-bold text-ok">✔ Meta del mes cumplida. Subila.</span> : <span className="block font-bold text-active">Faltan {k.perDayNeeded.toFixed(1)} km por día hasta fin de mes.</span>}
      </p>
      <p className="mt-2 border-t border-line pt-2 text-xs uppercase tracking-[0.1em] text-dim" data-yearline>
        Año {yk.year}: <span className="font-bold tabular-nums text-ink">{yk.total.toFixed(0)} km</span>{' '}
        <span className={`font-bold ${yDiff >= 0 ? 'text-ok' : 'text-alert'}`}>
          ({yDiff >= 0 ? '+' : '−'}
          {Math.abs(yDiff).toFixed(0)} vs {yk.year - 1})
        </span>
      </p>
    </HudFrame>
  );
}
