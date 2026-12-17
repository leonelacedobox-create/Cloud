import { HudFrame } from '@/components/hud/HudFrame';
import { Toggle } from '@/components/ui/Toggle';
import { parseHHMM } from '@/core/mission/weighIn';
import { useStore } from '@/core/storage/persisted';
import { setSetting, settingsStore } from '@/state/settings';

/** Hora del pesaje diario y su alerta. */
export function WeighPanel() {
  const st = useStore(settingsStore);
  return (
    <HudFrame label="Pesaje diario" accent={st.weighAlert ? 'active' : 'line'}>
      <label className="flex min-h-14 items-center justify-between gap-3 border-b border-line py-2">
        <span>
          <span className="block text-xs font-semibold uppercase tracking-[0.15em]">Hora del pesaje</span>
          <span className="mt-0.5 block text-[0.625rem] uppercase tracking-[0.1em] text-dim">En ayunas, después del baño, siempre igual</span>
        </span>
        <input
          type="time"
          value={st.weighAt}
          onChange={(e) => parseHHMM(e.target.value) !== null && setSetting('weighAt', e.target.value)}
          className="w-28 shrink-0 border border-line bg-void px-2 py-2 text-center text-lg font-bold text-ink outline-none focus:border-brand"
        />
      </label>
      <Toggle label="Alerta diaria" hint="Si pasa la hora sin pesaje, salta el aviso (una vez por día)" on={st.weighAlert} onChange={(v) => setSetting('weighAlert', v)} />
    </HudFrame>
  );
}
