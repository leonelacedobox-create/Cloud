import { HudFrame } from '@/components/hud/HudFrame';
import { Segmented } from '@/components/ui/Segmented';
import { eventDef, GAINS, GROUP_LABEL, HAPTIC_EVENTS, PATTERN_IDS, patternLabel, patternMs, resolvePattern, type HapticEvent, type HapticGroup, type PatternId } from '@/core/audio/haptics';
import { useStore } from '@/core/storage/persisted';
import { buzz } from '@/state/feedback';
import { setSetting, settingsStore } from '@/state/settings';

const GROUPS: readonly HapticGroup[] = ['carrera', 'entreno', 'avisos', 'interfaz'];

/** El ritmo del patrón dibujado: barras = vibra, huecos = pausa. */
function PatternBars({ ms }: { ms: readonly number[] }) {
  const total = patternMs(ms) || 1;
  let x = 0;
  return (
    <svg viewBox="0 0 100 6" preserveAspectRatio="none" className="h-1.5 w-full" aria-hidden="true">
      {ms.map((d, i) => {
        const w = (d / total) * 100;
        const r = i % 2 === 0 ? <rect key={i} x={x} y={0} width={Math.max(0.8, w)} height={6} fill="var(--color-active)" /> : null;
        x += w;
        return r;
      })}
    </svg>
  );
}

/** Patrones de vibración por evento: cada aviso con su ritmo, para reconocerlo sin mirar. */
export function HapticsPanel() {
  const st = useStore(settingsStore);
  const changed = Object.keys(st.hapticMap).length > 0;
  const set = (ev: HapticEvent, p: PatternId) => {
    const next = { ...st.hapticMap };
    if (p === eventDef(ev).def) delete next[ev];
    else next[ev] = p;
    setSetting('hapticMap', next);
  };
  return (
    <HudFrame label="Patrones de vibración" accent="line">
      <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">Cada evento con su ritmo: sabés qué pasó sin sacar el teléfono del brazo.</p>
      {!st.haptics && <p className="mt-1 text-[0.625rem] font-bold uppercase tracking-[0.12em] text-active">Vibración háptica apagada: solo vibra la carrera.</p>}
      {!st.vibrate && <p className="mt-1 text-[0.625rem] font-bold uppercase tracking-[0.12em] text-active">Vibración en carrera apagada (Correr → Ajustes).</p>}
      <p className="mb-1 mt-3 hud-label">Intensidad</p>
      <Segmented full label="Intensidad de vibración" value={st.hapticGain} options={GAINS} onChange={(v) => setSetting('hapticGain', v)} />
      {GROUPS.map((g) => (
        <div key={g} className="mt-4">
          <p className="mb-1 hud-label">{GROUP_LABEL[g]}</p>
          <ul className="flex flex-col">
            {HAPTIC_EVENTS.filter((e) => e.group === g).map((e) => {
              const cur = st.hapticMap[e.id] ?? e.def;
              const ms = resolvePattern(e.id, st.hapticMap, st.hapticGain);
              return (
                <li key={e.id} className="flex flex-wrap items-center gap-2 border-b border-line py-2 last:border-b-0" data-haptic={e.id}>
                  {/* angosto: el nombre arriba entero y el selector abajo */}
                  <div className="min-w-[8.5rem] flex-1">
                    <p className="text-[0.6875rem] font-semibold uppercase leading-tight tracking-[0.08em] text-ink">{e.label}</p>
                    <div className="mt-1.5">{ms.length ? <PatternBars ms={ms} /> : <p className="text-[0.5625rem] uppercase tracking-[0.12em] text-dim">Sin vibración</p>}</div>
                  </div>
                  <select
                    aria-label={`Patrón: ${e.label}`}
                    value={cur}
                    onChange={(ev) => set(e.id, ev.target.value as PatternId)}
                    className={`ml-auto h-11 w-28 shrink-0 border bg-void px-1.5 text-[0.6875rem] font-bold uppercase tracking-[0.04em] ${cur === e.def ? 'border-line text-ink' : 'border-active text-active'}`}
                  >
                    {PATTERN_IDS.map((p) => (
                      <option key={p} value={p}>
                        {patternLabel(p)}
                        {p === e.def ? ' ·' : ''}
                      </option>
                    ))}
                  </select>
                  <button type="button" onClick={() => buzz(e.id, { force: true })} aria-label={`Probar: ${e.label}`} className="flex size-11 shrink-0 items-center justify-center border border-line text-xs text-dim active:bg-ink active:text-void">
                    ▶
                  </button>
                </li>
              );
            })}
          </ul>
        </div>
      ))}
      {changed && (
        <button type="button" onClick={() => setSetting('hapticMap', {})} className="mt-3 h-11 w-full border border-line text-[0.625rem] font-bold uppercase tracking-[0.15em] text-dim">
          Volver a los de fábrica
        </button>
      )}
      <p className="mt-2 text-[0.5625rem] uppercase tracking-[0.12em] text-dim">«·» marca el de fábrica. iPhone no vibra desde la web: ahí manda el sonido.</p>
    </HudFrame>
  );
}
