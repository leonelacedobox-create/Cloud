import { HudFrame } from '@/components/hud/HudFrame';
import { fmtDuration } from '@/core/run/format';
import { INTERVAL_PRESETS, intervalTotalMs, type IntervalCfg } from '@/core/run/intervals';
import { useStore } from '@/core/storage/persisted';
import { setSetting, settingsStore } from '@/state/settings';

function Stepper({ label, value, step, min, max, fmt, onChange }: { label: string; value: number; step: number; min: number; max: number; fmt: (v: number) => string; onChange: (v: number) => void }) {
  return (
    <div className="flex items-center justify-between border-b border-line py-2 last:border-b-0">
      <span className="hud-label">{label}</span>
      <div className="flex items-center gap-2">
        <button type="button" className="size-11 border border-line text-lg text-dim active:bg-panel" onClick={() => onChange(Math.max(min, value - step))} aria-label={`Bajar ${label}`}>
          −
        </button>
        <span className="w-16 text-center text-lg font-bold tabular-nums">{fmt(value)}</span>
        <button type="button" className="size-11 border border-line text-lg text-dim active:bg-panel" onClick={() => onChange(Math.min(max, value + step))} aria-label={`Subir ${label}`}>
          +
        </button>
      </div>
    </div>
  );
}

const sec = (v: number) => fmtDuration(v * 1000);

/** Configuración de sprints: trabajo / descanso / rondas. */
export function IntervalPicker() {
  const { intervals: c } = useStore(settingsStore);
  const set = (patch: Partial<IntervalCfg>) => setSetting('intervals', { ...c, ...patch });
  return (
    <HudFrame label="Intervalos" accent="alert">
      <div className="grid grid-cols-2 gap-1">
        {INTERVAL_PRESETS.map((p) => {
          const on = p.cfg.workS === c.workS && p.cfg.restS === c.restS && p.cfg.rounds === c.rounds;
          return (
            <button key={p.label} type="button" onClick={() => setSetting('intervals', p.cfg)} className={`h-11 border text-[0.6875rem] font-bold uppercase ${on ? 'border-alert bg-alert text-void' : 'border-line text-dim'}`}>
              {p.label}
            </button>
          );
        })}
      </div>
      <div className="mt-3">
        <Stepper label="Correr al máximo" value={c.workS} step={10} min={10} max={600} fmt={sec} onChange={(v) => set({ workS: v })} />
        <Stepper label="Caminar" value={c.restS} step={10} min={0} max={600} fmt={sec} onChange={(v) => set({ restS: v })} />
        <Stepper label="Rondas" value={c.rounds} step={1} min={1} max={30} fmt={String} onChange={(v) => set({ rounds: v })} />
      </div>
      <p className="mt-2 text-right text-[0.625rem] uppercase tracking-[0.2em] text-dim">Total {fmtDuration(intervalTotalMs(c))}</p>
    </HudFrame>
  );
}
