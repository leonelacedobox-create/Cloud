import { HudFrame } from '@/components/hud/HudFrame';
import type { RunRecord } from '@/core/run/record';
import { RUN_TAGS, toggleTag } from '@/core/run/tags';
import { setRunTags } from '@/state/runs';

/** Terreno (uno) y clima (varios) de la carrera: con eso el análisis separa el ritmo real de las condiciones. */
export function RunTagsPicker({ run }: { run: RunRecord }) {
  const tags = run.tags ?? [];
  return (
    <HudFrame label="Terreno y clima" accent={tags.length ? 'active' : 'line'}>
      {(['terreno', 'clima'] as const).map((g) => (
        <div key={g} className="mb-2 last:mb-0" role="group" aria-label={g === 'terreno' ? 'Terreno' : 'Clima'}>
          <p className="hud-label mb-1">{g === 'terreno' ? 'Terreno (uno)' : 'Clima'}</p>
          <div className="flex flex-wrap gap-1.5">
            {RUN_TAGS.filter((t) => t.group === g).map((t) => {
              const on = tags.includes(t.id);
              return (
                <button
                  key={t.id}
                  type="button"
                  aria-pressed={on}
                  data-tag={t.id}
                  onClick={() => setRunTags(run.id, toggleTag(tags, t.id))}
                  className={`min-h-11 border px-3 text-[0.6875rem] font-bold uppercase tracking-[0.12em] ${on ? 'border-active bg-active text-void' : 'border-line text-dim'}`}
                >
                  {t.label}
                </button>
              );
            })}
          </div>
        </div>
      ))}
    </HudFrame>
  );
}
