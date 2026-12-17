import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { Toggle } from '@/components/ui/Toggle';
import { FOCUS_BLOCKS, focusStats } from '@/core/focus/focus';
import { useStore } from '@/core/storage/persisted';
import { dayKey, fmtDay } from '@/core/time/dates';
import { startFocus } from '@/state/focus';
import { setSetting, settingsStore } from '@/state/settings';
import { uiStore } from '@/state/ui';
import { pct } from '@/core/format/number';

const hhmm = (ts: number) => new Date(ts).toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit' });

/** Modo enfoque total: bloques con reloj, sin navegación ni avisos menores. */
export function FocusPanel() {
  const st = useStore(settingsStore);
  const { focusLog } = useStore(uiStore);
  const s = focusStats(focusLog, dayKey());
  const recent = focusLog.slice(-5).reverse();
  return (
    <HudFrame label="Modo enfoque total" accent="line">
      <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
        Pantalla completa con un reloj y la orden que importa. Sin pestañas, sin ruido. Salir antes de tiempo cuesta mantener apretado y queda registrado.
      </p>
      <p className="mb-1 mt-3 hud-label">Bloque</p>
      <div role="radiogroup" aria-label="Largo del bloque" className="grid grid-cols-5 gap-1.5" data-focus-min={st.focusMin}>
        {FOCUS_BLOCKS.map((m) => {
          const on = m === st.focusMin;
          return (
            <button
              key={m}
              type="button"
              role="radio"
              aria-checked={on}
              aria-label={`${m} minutos`}
              onClick={() => setSetting('focusMin', m)}
              className={`min-h-11 min-w-0 border text-xs font-bold tabular-nums ${on ? 'border-brand bg-brand text-void' : 'border-line text-dim active:bg-void'}`}
            >
              {m}′
            </button>
          );
        })}
      </div>
      <div className="mt-2">
        <Toggle label="Silenciar avisos menores" hint="Quedan en la campana. Las alertas críticas saltan igual." on={st.focusSilence} onChange={(v) => setSetting('focusSilence', v)} />
      </div>
      <Button className="mt-2" onClick={() => startFocus(st.focusMin)}>
        ◎ Empezar bloque de {st.focusMin} min
      </Button>

      <dl className="mt-3 grid grid-fit-20 gap-2 text-center" data-focus-stats>
        <div className="border border-line bg-void p-2">
          <dt className="text-[0.5625rem] uppercase tracking-[0.12em] text-dim">Hoy</dt>
          <dd className="text-sm font-bold tabular-nums text-ink">{s.todayBlocks} · {s.todayMin}′</dd>
        </div>
        <div className="border border-line bg-void p-2">
          <dt className="text-[0.5625rem] uppercase tracking-[0.12em] text-dim">7 días</dt>
          <dd className="text-sm font-bold tabular-nums text-ink">{s.weekMin}′</dd>
        </div>
        <div className="border border-line bg-void p-2">
          <dt className="text-[0.5625rem] uppercase tracking-[0.12em] text-dim">Cumplidos</dt>
          <dd className={`text-sm font-bold tabular-nums ${s.weekRate === null ? 'text-dim' : s.weekRate >= 0.8 ? 'text-ok' : s.weekRate >= 0.5 ? 'text-active' : 'text-alert'}`}>{s.weekRate === null ? '—' : pct(s.weekRate * 100)}</dd>
        </div>
      </dl>
      {recent.length > 0 && (
        <ul className="mt-2" aria-label="Últimos bloques">
          {recent.map((e) => (
            <li key={e.ts} className="flex items-baseline justify-between gap-2 border-b border-line py-1.5 text-[0.6875rem] uppercase tracking-[0.08em] last:border-b-0">
              <span className="text-dim tabular-nums">
                {fmtDay(e.date)} {hhmm(e.ts)}
              </span>
              <span className={`font-bold tabular-nums ${e.done ? 'text-ok' : 'text-alert'}`}>
                {e.done ? '✔' : '✘'} {e.min}′{e.leaves ? ` · ${e.leaves} sal.` : ''}
              </span>
            </li>
          ))}
        </ul>
      )}
    </HudFrame>
  );
}
