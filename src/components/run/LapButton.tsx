import { fmtDuration, fmtKm } from '@/core/run/format';
import { elapsedMs } from '@/core/run/engine';
import { lapRows } from '@/core/run/laps';
import { useReadable } from '@/core/store/store';
import { useNow } from '@/core/time/useNow';
import { lapSession, runStore } from '@/state/run';
import { useStore } from '@/core/storage/persisted';
import { settingsStore } from '@/state/settings';

/** Botón de vuelta: toque simple (un doble toque no cuenta dos). Muestra la vuelta en curso y la anterior. */
export function LapButton() {
  const s = useReadable(runStore);
  const now = useNow(useStore(settingsStore).eco ? 2000 : 1000).getTime();
  const last = s.laps.at(-1) ?? { e: 0, d: 0 };
  const cur = Math.max(0, elapsedMs(s, now) - last.e);
  const prev = s.laps.length ? lapRows(s.laps).at(-1)! : null;
  return (
    <button
      type="button"
      onClick={() => lapSession()}
      disabled={s.status !== 'running'}
      data-lapbtn
      className="flex h-11 min-w-0 flex-1 items-center justify-between gap-2 whitespace-nowrap border border-active bg-void px-3 text-[0.6875rem] font-bold uppercase tracking-[0.1em] text-active disabled:border-line disabled:text-dim"
    >
      <span>+ Vuelta {s.laps.length + 1}</span>
      <span className="tabular-nums">
        {fmtDuration(cur)}
        {prev && (
          <span className="ml-2 hidden text-dim min-[400px]:inline">
            V{prev.n} {fmtDuration(prev.ms)} · {fmtKm(prev.m)}
          </span>
        )}
      </span>
    </button>
  );
}
