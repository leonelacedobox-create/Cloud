import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { fmtSpan } from '@/core/mission/weighIn';
import { useStore } from '@/core/storage/persisted';
import { settingsStore } from '@/state/settings';
import { openWeigh } from '@/state/sheets';
import { useWeighStatus } from '@/state/weighIn';
import { latestEntry, weightsStore } from '@/state/weights';
import { dec } from '@/core/format/number';

const kg = (v: number) => dec(v);

/** Cuenta regresiva al próximo pesaje: ámbar si falta, rojo si se venció, verde si hoy ya está. */
export function WeighCountdownCard() {
  const s = useWeighStatus();
  const { weighAt } = useStore(settingsStore);
  const last = latestEntry(useStore(weightsStore));
  const tone = s.state === 'due' ? 'alert' : s.state === 'done' ? 'ok' : 'active';
  const color = { alert: 'text-alert', ok: 'text-ok', active: 'text-active' }[tone];
  return (
    <HudFrame label={`Pesaje · ${weighAt}`} accent={tone}>
      {s.state === 'due' ? (
        <>
          <p className={`text-2xl font-black uppercase leading-tight ${color}`}>Pesaje vencido</p>
          <p className="mt-1 text-xs font-semibold uppercase tracking-[0.1em] text-ink">Hace {fmtSpan(s.ms)}. A la balanza, ya.</p>
          <Button className="mt-3" onClick={openWeigh}>
            Registrar peso
          </Button>
        </>
      ) : s.state === 'done' ? (
        <div className="flex items-end justify-between gap-3">
          <div>
            <p className={`text-2xl font-black uppercase leading-tight ${color}`}>✔ Hoy {last ? `${kg(last.kg)} kg` : ''}</p>
            <p className="mt-1 hud-label">Próximo: mañana {weighAt}</p>
          </div>
          <p className="text-right text-sm font-bold tabular-nums text-dim">en {fmtSpan(s.ms)}</p>
        </div>
      ) : (
        <div className="flex items-end justify-between gap-3">
          <div>
            <p className="hud-label">Faltan</p>
            <p className={`text-3xl font-black tabular-nums leading-none ${color}`}>{fmtSpan(s.ms)}</p>
          </div>
          <p className="text-right text-xs uppercase tracking-[0.1em] text-dim">Hoy {weighAt} · en ayunas</p>
        </div>
      )}
    </HudFrame>
  );
}
