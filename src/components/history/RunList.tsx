import { useState } from 'react';
import { Button } from '@/components/ui/Button';
import { HudFrame } from '@/components/hud/HudFrame';
import { totals } from '@/core/history/filter';
import { fmtDuration, fmtKm, fmtSpeed, speedUnitLabel } from '@/core/run/format';
import { useStore } from '@/core/storage/persisted';
import { settingsStore } from '@/state/settings';
import type { RunRecord } from '@/core/run/record';
import { fmtDay } from '@/core/time/dates';
import { dec } from '@/core/format/number';
import { setTab } from '@/state/ui';
import { useEvacTags } from '@/modules/evacuation/EvacuationSummary';

/** Filas por página: con cientos de carreras, renderizar todo frena el cambio de pestaña. */
const PAGE = 25;

interface Props {
  /** ya en el orden en que se muestran (lo decide el filtro) */
  runs: readonly RunRecord[];
  onOpen?: (id: string) => void;
  /** total sin filtrar: si difiere, la lista está filtrada */
  total?: number;
  onClear?: () => void;
}

/** Lista de carreras guardadas, en el orden del filtro, paginada. */
export function RunList({ runs, onOpen, total = runs.length, onClear }: Props) {
  const unit = useStore(settingsStore).speedUnit;
  const evac = useEvacTags();
  const [shown, setShown] = useState(PAGE);
  const list = runs.slice(0, shown);
  const rest = Math.max(0, runs.length - shown);
  const t = totals(runs);
  const filtered = total !== runs.length;
  return (
    <HudFrame label={`Carreras · ${filtered ? `${runs.length} de ${total}` : runs.length} · ${dec(t.km)} km`} accent="line">
      {filtered && runs.length > 0 && (
        <p className="mb-1 text-[0.625rem] uppercase tracking-[0.12em] text-dim" data-run-totals>
          {fmtDuration(t.ms)} en total · ritmo medio <span className="text-active">{fmtSpeed(t.paceS, unit)}</span> {speedUnitLabel(unit)}
        </p>
      )}
      {list.length === 0 &&
        (total === 0 ? (
          <div data-empty="runs">
            <p className="text-xs uppercase tracking-[0.2em] text-dim">Sin carreras. El historial no se llena solo.</p>
            <Button className="mt-3" onClick={() => setTab('run')}>
              Salir a correr ›
            </Button>
          </div>
        ) : (
          <div className="flex flex-col items-start gap-2">
            <p className="text-xs uppercase tracking-[0.2em] text-dim">Ninguna carrera pasa el filtro.</p>
            {onClear && (
              <button type="button" onClick={onClear} className="min-h-11 border border-line px-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] text-ink active:bg-void">
                Limpiar filtros
              </button>
            )}
          </div>
        ))}
      <ul>
        {list.map((r) => (
          <li key={r.id} className="border-b border-line last:border-b-0">
            <button type="button" onClick={() => onOpen?.(r.id)} className="flex w-full items-center gap-3 py-3 text-left active:bg-void">
              <span className="shrink-0 whitespace-nowrap">
                <span className="block text-[0.6875rem] tracking-[0.05em] text-dim">{fmtDay(r.date).slice(0, 5)}</span>
                <span className={`block text-[0.5625rem] uppercase tracking-[0.2em] ${evac.get(r.id)?.tone ?? 'text-dim'}`}>
                  {evac.get(r.id)?.text ?? (r.source === 'manual' ? 'Manual' : r.intervals ? 'Interv.' : 'GPS')}
                </span>
              </span>
              <span className="min-w-0 flex-1 whitespace-nowrap text-xl font-bold tabular-nums">
                {fmtKm(r.distanceM)}
                <span className="ml-1 text-[0.625rem] text-dim">KM</span>
              </span>
              {/* ritmo arriba, duración abajo: una sola columna angosta que entra con letra grande */}
              <span className="flex shrink-0 flex-col items-end whitespace-nowrap text-xs tabular-nums">
                <span className="text-active">
                  {fmtSpeed(r.avgPaceS, unit)}
                  {unit === 'kmh' && <span className="ml-0.5 text-[0.5625rem] text-dim">KM/H</span>}
                </span>
                <span className="text-dim">{fmtDuration(r.durationMs)}</span>
              </span>
            </button>
          </li>
        ))}
      </ul>
      {rest > 0 && (
        <button type="button" onClick={() => setShown((n) => n + PAGE)} className="mt-2 min-h-12 w-full border border-line text-[0.625rem] font-bold uppercase tracking-[0.2em] text-dim active:bg-void">
          Ver {Math.min(PAGE, rest)} más · quedan {rest}
        </button>
      )}
    </HudFrame>
  );
}
