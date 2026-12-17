import { drainPerHour, minutesLeft } from '@/core/device/battery';
import { fmtDuration } from '@/core/run/format';
import { useReadable } from '@/core/store/store';
import { gpsCadence, powerStore } from '@/state/runPower';
import { dec, pct } from '@/core/format/number';

/** En carrera: batería y, con consumo medido, cuánto te queda. Sin API de batería (iPhone), nada. */
export function BatteryTag() {
  const p = useReadable(powerStore);
  const last = p.samples.at(-1);
  if (!last) return null;
  const left = minutesLeft(last.level, drainPerHour(p.samples));
  const tone = last.level < 15 ? 'text-alert' : last.level < 30 ? 'text-active' : 'text-dim';
  return (
    <span className={`font-bold tabular-nums ${tone}`} data-batt={last.level} aria-label={`Batería ${last.level} por ciento${left !== null ? `, alcanza para unos ${left} minutos` : ''}`}>
      ▮{pct(last.level)}{left !== null && last.level < 30 ? ` ~${left}′` : ''}
    </span>
  );
}

/** Informe: lo que costó la carrera en batería y cómo anduvo el GPS. */
export function PowerLine({ activeMs }: { activeMs: number }) {
  const p = useReadable(powerStore);
  const first = p.samples[0];
  const last = p.samples.at(-1);
  const rate = drainPerHour(p.samples);
  const g = gpsCadence(p, activeMs);
  if (!first && !g) return null;
  return (
    <p className="text-center text-xs uppercase leading-relaxed tracking-[0.12em] text-dim" data-power>
      {first && last && (
        <span className="block">
          Batería {first.level} → {pct(last.level)}{rate !== null ? ` · ${dec(rate, 0)} %/h` : ''}
          {rate !== null && rate > 0 ? ` · con 100 % aguanta ${fmtDuration((95 / rate) * 3_600_000)}` : ''}
        </span>
      )}
      {g && (
        <span className={`block ${g.perMin < 20 || g.acc > 20 ? 'text-alert' : ''}`}>
          GPS: {dec(g.perMin, 0)} lecturas/min · ±{dec(g.acc, 0)} m promedio{g.perMin < 20 ? ' · el sistema lo estrangula (ahorro de energía del teléfono)' : ''}
        </span>
      )}
    </p>
  );
}
