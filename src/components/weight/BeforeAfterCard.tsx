import { useId, useMemo, useRef, useState, type PointerEvent } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Segmented } from '@/components/ui/Segmented';
import { comparison, timelineItems, type TimelineItem } from '@/core/body/gallery';
import { useStore } from '@/core/storage/persisted';
import { fmtDay } from '@/core/time/dates';
import { galleryStore } from '@/state/gallery';
import { photosStore } from '@/state/photos';
import { weightAt, type WeightEntry } from '@/state/weights';
import { dec } from '@/core/format/number';

type Mode = 'slide' | 'fade';
const MODES = [
  { value: 'slide', label: 'Corte' },
  { value: 'fade', label: 'Fundido' },
] as const;
const n1 = (v: number) => dec(v);
const signed = (v: number) => `${v > 0.05 ? '+' : v < -0.05 ? '−' : '±'}${n1(Math.abs(v))}`;
const clamp = (v: number) => Math.min(100, Math.max(0, Math.round(v)));

/** Antes / después: dos fotos de la línea de tiempo, una sobre otra, con un corte que se arrastra. */
export function BeforeAfterCard({ entries, startKg }: { entries: readonly WeightEntry[]; startKg: number }) {
  const gallery = useStore(galleryStore);
  const controls = useStore(photosStore);
  const items = useMemo(() => timelineItems(gallery, controls), [gallery, controls]);
  const [aKey, setA] = useState<string | null>(null);
  const [bKey, setB] = useState<string | null>(null);
  const [mode, setMode] = useState<Mode>('slide');
  const [pos, setPos] = useState(50);
  const stage = useRef<HTMLDivElement>(null);
  const dragging = useRef(false);
  const rangeId = useId();

  if (items.length < 2) {
    return (
      <HudFrame label="Antes / después" accent="line">
        <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">Con 2 fotos en la línea de tiempo se arma el comparador. Sacate la de hoy.</p>
      </HudFrame>
    );
  }

  const a = items.find((i) => i.key === aKey) ?? items[0]!;
  const b = items.find((i) => i.key === bKey) ?? items[items.length - 1]!;
  const kg = (i: TimelineItem) => weightAt(entries, i.date, startKg);
  // los números van siempre en orden cronológico; intercambiar solo cambia qué foto queda de cada lado
  const [early, late] = a.date <= b.date ? [a, b] : [b, a];
  const c = comparison({ date: early.date, kg: kg(early) }, { date: late.date, kg: kg(late) });
  const same = a.key === b.key;

  const fromPointer = (e: PointerEvent) => {
    const r = stage.current?.getBoundingClientRect();
    if (r && r.width) setPos(clamp(((e.clientX - r.left) / r.width) * 100));
  };
  const opt = (i: TimelineItem) => `${fmtDay(i.date)} · ${n1(kg(i))} kg${i.tag ? ` · ${i.tag}` : ''}`;
  const pick = (label: string, cur: TimelineItem, set: (k: string) => void) => (
    <label className="flex min-w-0 flex-1 flex-col gap-1 text-[0.625rem] uppercase tracking-[0.12em] text-dim">
      {label}
      <select value={cur.key} onChange={(e) => set(e.target.value)} className="h-11 min-w-0 border border-line bg-void px-1.5 text-xs font-bold tabular-nums text-ink">
        {items.map((i) => (
          <option key={i.key} value={i.key}>
            {opt(i)}
          </option>
        ))}
      </select>
    </label>
  );

  const verdict = same
    ? { tone: 'text-dim', text: 'Elegiste la misma foto dos veces.' }
    : c.kg < -0.05
      ? { tone: 'text-ok', text: `${signed(c.kg)} kg en ${c.days} días${c.perWeek !== null ? ` (${signed(c.perWeek)} por semana)` : ''}. Se nota. Seguí.` }
      : { tone: 'text-alert', text: `${signed(c.kg)} kg en ${c.days} días. La foto no miente: ajustá.` };

  return (
    <HudFrame label="Antes / después" accent="line">
      <div className="flex items-end gap-2">
        {pick('Antes', a, setA)}
        <button
          type="button"
          onClick={() => {
            setA(b.key);
            setB(a.key);
          }}
          aria-label="Intercambiar antes y después"
          className="flex h-11 w-11 shrink-0 items-center justify-center border border-line text-sm text-dim"
        >
          ⇄
        </button>
        {pick('Después', b, setB)}
      </div>

      <div className="mt-3">
        <Segmented label="Modo de comparación" value={mode} options={MODES} onChange={setMode} full />
      </div>

      <div
        ref={stage}
        className="relative mx-auto mt-3 aspect-[3/4] w-full max-w-sm select-none overflow-hidden border border-line bg-void"
        style={{ touchAction: 'pan-y' }}
        onPointerDown={(e) => {
          dragging.current = true;
          e.currentTarget.setPointerCapture(e.pointerId);
          fromPointer(e);
        }}
        onPointerMove={(e) => dragging.current && fromPointer(e)}
        onPointerUp={() => (dragging.current = false)}
        onPointerCancel={() => (dragging.current = false)}
        data-compare={`${a.date}|${b.date}`}
        data-pos={pos}
      >
        <img src={a.dataUrl} alt={`Antes: ${fmtDay(a.date)}`} className="absolute inset-0 size-full object-cover" draggable={false} />
        <img
          src={b.dataUrl}
          alt={`Después: ${fmtDay(b.date)}`}
          className="absolute inset-0 size-full object-cover"
          draggable={false}
          style={mode === 'slide' ? { clipPath: `inset(0 0 0 ${pos}%)` } : { opacity: pos / 100 }}
        />
        {mode === 'slide' && (
          <div className="pointer-events-none absolute inset-y-0 w-0.5 -translate-x-1/2 bg-active" style={{ left: `${pos}%` }}>
            <span className="absolute left-1/2 top-1/2 flex size-8 -translate-x-1/2 -translate-y-1/2 items-center justify-center border-2 border-active bg-void text-xs font-bold text-active">⇆</span>
          </div>
        )}
        <span className="pointer-events-none absolute left-0 top-0 bg-void/85 px-1.5 py-0.5 text-[0.625rem] font-bold uppercase tracking-[0.12em] text-dim">Antes · {fmtDay(a.date).slice(0, 5)}</span>
        <span className="pointer-events-none absolute right-0 top-0 bg-void/85 px-1.5 py-0.5 text-[0.625rem] font-bold uppercase tracking-[0.12em] text-active">Después · {fmtDay(b.date).slice(0, 5)}</span>
      </div>

      <div className="mt-2">
        <label htmlFor={rangeId} className="text-[0.625rem] uppercase tracking-[0.15em] text-dim">
          {mode === 'slide' ? 'Posición del corte' : 'Fundido hacia después'}
        </label>
        <input id={rangeId} type="range" min={0} max={100} step={1} value={pos} onChange={(e) => setPos(Number(e.target.value))} aria-valuetext={`${pos} %`} className="mt-1 h-11 w-full accent-[var(--color-active)]" />
      </div>

      <dl className="mt-2 grid grid-cols-3 gap-2 text-center tabular-nums">
        <div className="border border-line bg-void p-2">
          <dt className="text-[0.5625rem] uppercase tracking-[0.15em] text-dim">Días</dt>
          <dd className="text-sm font-bold text-ink">{c.days}</dd>
        </div>
        <div className="border border-line bg-void p-2">
          <dt className="text-[0.5625rem] uppercase tracking-[0.15em] text-dim">Cambio</dt>
          <dd className={`text-sm font-bold ${c.kg < -0.05 ? 'text-ok' : c.kg > 0.05 ? 'text-alert' : 'text-dim'}`}>{signed(c.kg)} kg</dd>
        </div>
        <div className="border border-line bg-void p-2">
          <dt className="text-[0.5625rem] uppercase tracking-[0.15em] text-dim">Por semana</dt>
          <dd className="text-sm font-bold text-ink">{c.perWeek === null ? '—' : `${signed(c.perWeek)}`}</dd>
        </div>
      </dl>
      <p className={`mt-2 text-xs font-bold uppercase leading-relaxed tracking-[0.12em] ${verdict.tone}`} data-compare-verdict>
        {verdict.text}
      </p>
    </HudFrame>
  );
}
