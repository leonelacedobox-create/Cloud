import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Sheet } from '@/components/ui/Sheet';
import { CAT_LABEL, CAT_ORDER, type PatchCat, type PatchState } from '@/core/mission/patches';
import { fmtDay } from '@/core/time/dates';
import { usePatches } from '@/state/patches';
import { pct } from '@/core/format/number';

/** Contorno de cada rama (viewBox 0 0 64 64). */
const SHAPE: Record<PatchCat, string> = {
  peso: 'M32 3 L57 17.5 L57 46.5 L32 61 L7 46.5 L7 17.5 Z',
  carrera: 'M8 6 H56 V34 C56 48 45 56 32 61 C19 56 8 48 8 34 Z',
  disciplina: 'M32 4 A28 28 0 1 1 31.99 4 Z',
  fuerza: 'M32 3 L61 32 L32 61 L3 32 Z',
  registro: 'M20 5 H44 L59 20 V44 L44 59 H20 L5 44 V20 Z',
};
/** Costura interior (más chica, punteada). */
const INNER: Record<PatchCat, string> = {
  peso: 'M32 9 L52 20.5 L52 43.5 L32 55 L12 43.5 L12 20.5 Z',
  carrera: 'M13 11 H51 V34 C51 45 42 51.5 32 55.5 C22 51.5 13 45 13 34 Z',
  disciplina: 'M32 9 A23 23 0 1 1 31.99 9 Z',
  fuerza: 'M32 10 L54 32 L32 54 L10 32 Z',
  registro: 'M22 10 H42 L54 22 V42 L42 54 H22 L10 42 V22 Z',
};

/** Parche bordado: a color si está ganado, apagado con avance si no. */
export function PatchBadge({ p, size = 56 }: { p: PatchState; size?: number }) {
  const on = !!p.earned;
  const c = on ? 'var(--color-ok)' : 'var(--color-mute)';
  const fs = p.def.glyph.length >= 4 ? 13 : p.def.glyph.length === 3 ? 16 : 20;
  return (
    <svg viewBox="0 0 64 64" width={size} height={size} aria-hidden="true" className="shrink-0">
      <path d={SHAPE[p.def.cat]} fill={on ? 'color-mix(in srgb, var(--color-ok) 12%, var(--color-void))' : 'var(--color-void)'} stroke={c} strokeWidth={on ? 3 : 2} strokeLinejoin="miter" />
      <path d={INNER[p.def.cat]} fill="none" stroke={c} strokeWidth={1.2} strokeDasharray="2.5 2" opacity={on ? 0.8 : 0.4} />
      <text x="32" y="33" textAnchor="middle" dominantBaseline="central" fontSize={fs} fontWeight={900} fill={on ? 'var(--color-ok)' : 'var(--color-dim)'} style={{ fontFamily: 'inherit', letterSpacing: '-0.02em' }}>
        {p.def.glyph}
      </text>
    </svg>
  );
}

/** Parches tácticos por hitos: peso, carrera, disciplina, fuerza y registro. */
export function PatchesCard() {
  const list = usePatches();
  const [open, setOpen] = useState<string | null>(null);
  if (!list.length) return null;
  const got = list.filter((p) => p.earned);
  const last = [...got].sort((a, b) => (a.earned! < b.earned! ? 1 : a.earned! > b.earned! ? -1 : 0))[0];
  const next = list.filter((p) => !p.earned).sort((a, b) => b.progress - a.progress)[0];
  const cur = list.find((p) => p.def.id === open) ?? null;

  return (
    <HudFrame label={`Parches tácticos · ${got.length}/${list.length}`} accent={got.length === list.length ? 'ok' : 'line'}>
      {last && (
        <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
          Último: <span className="font-bold text-ok">{last.def.name}</span> · {fmtDay(last.earned!)}
        </p>
      )}
      {next && (
        <p className="mt-1 text-xs font-bold uppercase leading-relaxed tracking-[0.12em] text-active" data-next-patch={next.def.id}>
          Próximo: {next.def.name} · {next.left}
        </p>
      )}
      <div className="mt-3 flex flex-col gap-3">
        {CAT_ORDER.map((cat) => {
          const row = list.filter((p) => p.def.cat === cat);
          return (
            <div key={cat}>
              <p className="mb-1.5 text-[0.625rem] uppercase tracking-[0.2em] text-dim">
                {CAT_LABEL[cat]} · {row.filter((p) => p.earned).length}/{row.length}
              </p>
              <div className="grid grid-fit-18 gap-2">
                {row.map((p) => (
                  <button
                    key={p.def.id}
                    type="button"
                    onClick={() => setOpen(p.def.id)}
                    aria-label={`${p.def.name}: ${p.earned ? `ganado el ${fmtDay(p.earned)}` : `bloqueado, ${p.left}`}`}
                    className="flex min-w-0 flex-col items-center gap-1 border border-transparent py-1 active:border-line"
                    data-patch={p.def.id}
                    data-earned={p.earned ? '1' : '0'}
                  >
                    <PatchBadge p={p} size={48} />
                    <span className={`line-clamp-2 w-full break-words text-center text-[0.5625rem] uppercase leading-tight tracking-[0.04em] ${p.earned ? 'text-ink' : 'text-dim'}`}>{p.def.name}</span>
                    {!p.earned && (
                      <span className="h-0.5 w-10 bg-line" aria-hidden="true">
                        <span className="block h-full bg-active" style={{ width: `${Math.round(p.progress * 100)}%` }} />
                      </span>
                    )}
                  </button>
                ))}
              </div>
            </div>
          );
        })}
      </div>

      <Sheet open={!!cur} title={cur ? cur.def.name : ''} tone={cur?.earned ? 'ok' : 'active'} onClose={() => setOpen(null)}>
        {cur && (
          <div className="flex flex-col items-center gap-3 text-center" data-patch-sheet={cur.def.id}>
            <PatchBadge p={cur} size={120} />
            <p className="text-[0.625rem] uppercase tracking-[0.2em] text-dim">{CAT_LABEL[cur.def.cat]}</p>
            <p className="text-sm uppercase leading-relaxed tracking-[0.1em] text-ink">{cur.def.how}</p>
            {cur.earned ? (
              <p className="text-sm font-bold uppercase tracking-[0.15em] text-ok">✔ Ganado el {fmtDay(cur.earned)}</p>
            ) : (
              <div className="w-full">
                <div className="h-2 w-full border border-line bg-void">
                  <div className="h-full bg-active" style={{ width: `${Math.round(cur.progress * 100)}%` }} />
                </div>
                <p className="mt-2 text-xs font-bold uppercase tracking-[0.15em] text-active">
                  {pct(cur.progress * 100)} · {cur.left}
                </p>
              </div>
            )}
          </div>
        )}
      </Sheet>
    </HudFrame>
  );
}
