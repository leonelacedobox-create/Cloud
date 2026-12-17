import { useState, type ReactNode } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Field } from '@/components/ui/Field';
import { Segmented } from '@/components/ui/Segmented';
import { activeCount, DISTS, filterText, KINDS, PERIODS, Q_MAX, SORTS } from '@/core/history/filter';
import type { RunRecord } from '@/core/run/record';
import { RUN_TAGS, type RunTag } from '@/core/run/tags';
import { useStore } from '@/core/storage/persisted';
import { clearRunFilter, setRunFilter, uiStore } from '@/state/ui';

const GROUP_LABEL: Record<string, string> = { terreno: 'Terreno', clima: 'Clima' };

function Chip({ on, onClick, children }: { on: boolean; onClick: () => void; children: ReactNode }) {
  return (
    <button
      type="button"
      aria-pressed={on}
      onClick={onClick}
      className={`min-h-11 border px-3 text-[0.625rem] font-bold uppercase tracking-[0.15em] ${on ? 'border-active bg-active text-void' : 'border-line text-dim active:bg-void'}`}
    >
      {children}
    </button>
  );
}

/** Orden siempre a mano; período, distancia, tipo, etiquetas y notas en un panel plegable. Se guardan entre visitas. */
export function RunFilters({ runs }: { runs: readonly RunRecord[] }) {
  const f = useStore(uiStore).runFilter;
  const [open, setOpen] = useState(false);
  const n = activeCount(f);
  // solo las etiquetas que alguna carrera usa (y las ya elegidas, para poder sacarlas)
  const used = RUN_TAGS.filter((t) => f.tags.includes(t.id) || runs.some((r) => r.tags?.includes(t.id)));
  const groups = [...new Set(used.map((t) => t.group))];
  const toggleTag = (id: RunTag) => setRunFilter({ tags: f.tags.includes(id) ? f.tags.filter((t) => t !== id) : [...f.tags, id] });

  return (
    <HudFrame label="Filtros" accent={n ? 'active' : 'line'}>
      <Segmented full label="Ordenar carreras" value={f.sort} options={SORTS} onChange={(sort) => setRunFilter({ sort })} />
      <div className="mt-2 flex gap-2">
        <button
          type="button"
          aria-expanded={open}
          aria-controls="run-filter-body"
          onClick={() => setOpen((o) => !o)}
          className={`flex min-h-11 flex-1 items-center justify-between border px-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] ${n ? 'border-active text-active' : 'border-line text-ink'} active:bg-void`}
        >
          <span>
            Filtrar
            {n > 0 && (
              <span data-filter-count>
                {' '}· {n}
                <span className="sr-only"> {n === 1 ? 'activo' : 'activos'}</span>
              </span>
            )}
          </span>
          <span aria-hidden>{open ? '▴' : '▾'}</span>
        </button>
        {n > 0 && (
          <button type="button" onClick={clearRunFilter} className="min-h-11 border border-line px-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] text-dim active:bg-void">
            Limpiar
          </button>
        )}
      </div>
      {n > 0 && !open && (
        <p className="mt-2 text-[0.625rem] uppercase tracking-[0.1em] text-active" data-filter-text>
          {filterText(f)}
        </p>
      )}
      {open && (
        <div id="run-filter-body" className="mt-3 flex flex-col gap-3">
          <div>
            <p className="mb-1 hud-label">Período</p>
            <Segmented full label="Período" value={f.period} options={PERIODS} onChange={(period) => setRunFilter({ period })} />
          </div>
          <div>
            <p className="mb-1 hud-label">Distancia (km)</p>
            <Segmented full label="Distancia en km" value={f.dist} options={DISTS} onChange={(dist) => setRunFilter({ dist })} />
          </div>
          <div role="group" aria-label="Tipo de carrera">
            <p className="mb-1 hud-label">Tipo</p>
            <div className="flex flex-wrap gap-1.5">
              {KINDS.filter((k) => k.value !== 'all').map((k) => (
                <Chip key={k.value} on={f.kind === k.value} onClick={() => setRunFilter({ kind: f.kind === k.value ? 'all' : k.value })}>
                  {k.label}
                </Chip>
              ))}
            </div>
          </div>
          {groups.map((g) => (
            <div key={g} role="group" aria-label={`Etiquetas de ${GROUP_LABEL[g]?.toLowerCase() ?? g}`}>
              <p className="mb-1 hud-label">{GROUP_LABEL[g] ?? g}</p>
              <div className="flex flex-wrap gap-1.5">
                {used
                  .filter((t) => t.group === g)
                  .map((t) => (
                    <Chip key={t.id} on={f.tags.includes(t.id)} onClick={() => toggleTag(t.id)}>
                      {t.label}
                    </Chip>
                  ))}
              </div>
            </div>
          ))}
          {groups.length > 1 && <p className="-mt-1 text-[0.625rem] text-dim">Dentro de un grupo vale cualquiera; entre grupos, todas.</p>}
          <Field label="Buscar en notas" type="search" value={f.q} maxLength={Q_MAX} placeholder="ej.: costanera" enterKeyHint="search" onChange={(e) => setRunFilter({ q: e.target.value })} />
        </div>
      )}
    </HudFrame>
  );
}
