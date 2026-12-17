import type { Broken } from '@/core/records/records';
import { PR_LABEL, prGain, prValue } from './prText';

/** Banner de récords rotos al terminar una carrera. */
export function NewRecords({ list }: { list: readonly Broken[] }) {
  if (!list.length) return null;
  return (
    <section className="border-2 border-ok bg-ok/10 p-3" role="status">
      <p className="text-xs font-black uppercase tracking-[0.3em] text-ok">★ Nuevo récord{list.length > 1 ? 's' : ''}</p>
      <ul className="mt-2 flex flex-col gap-1">
        {list.map((b) => (
          <li key={b.kind} className="flex items-baseline justify-between text-[0.6875rem] uppercase tracking-[0.1em]">
            <span className="text-ink">{PR_LABEL[b.kind]}</span>
            <span className="tabular-nums">
              <b className="text-ok">{prValue(b.kind, b.value)}</b> <span className="text-dim">({prGain(b.kind, b.value, b.previous)})</span>
            </span>
          </li>
        ))}
      </ul>
    </section>
  );
}
