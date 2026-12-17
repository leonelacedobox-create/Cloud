import { useEffect, useMemo, useRef, useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { ConfirmButton } from '@/components/ui/ConfirmButton';
import { PhotoPicker } from '@/components/ui/PhotoPicker';
import { Sheet } from '@/components/ui/Sheet';
import { GALLERY_CAP, GALLERY_OPTS, photoDue, timelineItems, type TimelineItem } from '@/core/body/gallery';
import { useStore } from '@/core/storage/persisted';
import { daysBetween, dayKey, fmtDay } from '@/core/time/dates';
import { addGalleryPhoto, deleteGalleryPhoto, galleryStore } from '@/state/gallery';
import { notify } from '@/state/notify';
import { photosStore } from '@/state/photos';
import { storageUsage } from '@/state/storage';
import { weightAt, type WeightEntry } from '@/state/weights';
import { dec } from '@/core/format/number';

const n1 = (v: number) => dec(v);
const signed = (v: number) => `${v > 0.05 ? '+' : v < -0.05 ? '−' : '±'}${n1(Math.abs(v))}`;
const deltaTone = (v: number) => (v < -0.05 ? 'text-ok' : v > 0.05 ? 'text-alert' : 'text-dim');

/** Línea de tiempo de fotos: una por semana, del día 1 a hoy, con el peso de cada fecha. */
export function ProgressGallery({ entries, startKg }: { entries: readonly WeightEntry[]; startKg: number }) {
  const gallery = useStore(galleryStore);
  const controls = useStore(photosStore);
  const today = dayKey();
  const items = useMemo(() => timelineItems(gallery, controls), [gallery, controls]);
  const kgOf = (i: TimelineItem) => weightAt(entries, i.date, startKg);
  const first = items[0];
  const due = photoDue(
    items.map((i) => i.date),
    today,
  );
  const hasToday = gallery.some((p) => p.date === today);
  const [open, setOpen] = useState<number | null>(null);
  const strip = useRef<HTMLDivElement>(null);

  // la más nueva a la vista
  useEffect(() => {
    const el = strip.current;
    if (el) el.scrollLeft = el.scrollWidth;
  }, [items.length]);

  const onPick = (u: string) => {
    if (storageUsage().level === 'full') {
      notify({ tone: 'alert', title: 'Almacenamiento lleno', body: 'No entra otra foto. Compactá carreras viejas o exportá un respaldo en Ajustes.' });
      return;
    }
    const before = gallery.length;
    const n = addGalleryPhoto(u);
    const thinned = !hasToday && n === before && before >= GALLERY_CAP;
    notify({
      tone: 'ok',
      title: hasToday ? 'Foto de hoy reemplazada' : 'Foto guardada',
      body: thinned ? `Tope de ${GALLERY_CAP}: salió la intermedia más pegada a otra. Primera y última quedan.` : `${n} ${n === 1 ? 'foto' : 'fotos'} en la línea de tiempo.`,
    });
  };

  const status =
    due.level === 'none'
      ? { tone: 'text-alert', text: 'Sin fotos. Sacate la primera hoy: sin registro no hay prueba.' }
      : due.level === 'due'
        ? { tone: 'text-active', text: `Última foto hace ${due.days} días. Toca foto: misma luz, misma pose.` }
        : { tone: 'text-ok', text: due.days === 0 ? 'Foto de hoy hecha. Próxima en 7 días.' : `Al día · próxima en ${due.next} ${due.next === 1 ? 'día' : 'días'}.` };

  const cur = open === null ? null : items[open];
  const prev = open !== null && open > 0 ? items[open - 1] : undefined;

  return (
    <HudFrame label="Línea de tiempo" accent="line">
      <p className={`text-xs font-bold uppercase leading-relaxed tracking-[0.12em] ${status.tone}`} data-photo-due={due.level}>
        {status.text}
      </p>
      {items.length > 0 && (
        <>
          <p className="mt-1 text-[0.625rem] uppercase tracking-[0.15em] text-dim">
            {items.length} {items.length === 1 ? 'foto' : 'fotos'} · desde {fmtDay(first!.date)}
          </p>
          <div ref={strip} className="-mx-1 mt-3 flex snap-x gap-2 overflow-x-auto px-1 pb-2" data-gallery>
            {items.map((it, idx) => {
              const kg = kgOf(it);
              const d = kg - kgOf(first!);
              return (
                <button
                  key={it.key}
                  type="button"
                  onClick={() => setOpen(idx)}
                  aria-label={`Foto del ${fmtDay(it.date)}, ${n1(kg)} kg${it.tag ? `, ${it.tag}` : ''}`}
                  className="relative w-24 shrink-0 snap-end border border-line bg-void"
                  data-photo={it.date}
                >
                  <img src={it.dataUrl} alt="" className="aspect-[3/4] w-full object-cover" draggable={false} loading="lazy" />
                  {it.tag && <span className="absolute left-0 top-0 bg-void/80 px-1 text-[0.5625rem] font-bold uppercase tracking-[0.1em] text-active">{it.tag}</span>}
                  <span className="absolute inset-x-0 bottom-0 flex flex-col bg-void/85 px-1 py-0.5 text-left tabular-nums">
                    <span className="text-[0.5625rem] text-dim">{fmtDay(it.date).slice(0, 5)}</span>
                    <span className="flex justify-between text-[0.625rem] font-bold">
                      <span className="text-ink">{n1(kg)}</span>
                      {idx > 0 && <span className={deltaTone(d)}>{signed(d)}</span>}
                    </span>
                  </span>
                </button>
              );
            })}
          </div>
        </>
      )}
      <div className="mt-3">
        <PhotoPicker options={GALLERY_OPTS} capture="environment" tone={due.level === 'ok' ? 'ghost' : 'active'} onPicked={onPick}>
          {hasToday ? 'Reemplazar la de hoy' : 'Foto de hoy'}
        </PhotoPicker>
      </div>
      <p className="mt-2 text-[0.625rem] uppercase leading-relaxed tracking-[0.12em] text-dim">
        Una por día, tope {GALLERY_CAP}. Al pasarlo sale la intermedia más pegada a otra: primera y última quedan siempre.
      </p>

      <Sheet open={cur !== null && cur !== undefined} title={cur ? `Foto · ${fmtDay(cur.date)}` : ''} onClose={() => setOpen(null)}>
        {cur && (
          <div className="flex flex-col gap-3" data-photo-sheet={cur.date}>
            <img src={cur.dataUrl} alt={`Foto del ${fmtDay(cur.date)}`} className="mx-auto max-h-[50dvh] w-auto border border-line object-contain" draggable={false} />
            <dl className="grid grid-cols-3 gap-2 text-center tabular-nums">
              <div className="border border-line bg-void p-2">
                <dt className="text-[0.5625rem] uppercase tracking-[0.15em] text-dim">Peso</dt>
                <dd className="text-sm font-bold text-ink">{n1(kgOf(cur))} kg</dd>
              </div>
              <div className="border border-line bg-void p-2">
                <dt className="text-[0.5625rem] uppercase tracking-[0.15em] text-dim">Total</dt>
                <dd className={`text-sm font-bold ${deltaTone(kgOf(cur) - kgOf(first!))}`}>{open ? `${signed(kgOf(cur) - kgOf(first!))} kg` : '—'}</dd>
              </div>
              <div className="border border-line bg-void p-2">
                <dt className="text-[0.5625rem] uppercase tracking-[0.15em] text-dim">{prev ? `En ${daysBetween(prev.date, cur.date)} d` : 'Anterior'}</dt>
                <dd className={`text-sm font-bold ${prev ? deltaTone(kgOf(cur) - kgOf(prev)) : 'text-dim'}`}>{prev ? `${signed(kgOf(cur) - kgOf(prev))} kg` : '—'}</dd>
              </div>
            </dl>
            <div className="grid grid-cols-2 gap-2">
              <button type="button" disabled={!open} onClick={() => setOpen((o) => (o ? o - 1 : o))} className="h-11 border border-line text-xs font-bold uppercase tracking-[0.15em] text-ink disabled:opacity-30">
                ◀ Anterior
              </button>
              <button
                type="button"
                disabled={open === items.length - 1}
                onClick={() => setOpen((o) => (o !== null && o < items.length - 1 ? o + 1 : o))}
                className="h-11 border border-line text-xs font-bold uppercase tracking-[0.15em] text-ink disabled:opacity-30"
              >
                Siguiente ▶
              </button>
            </div>
            {cur.id ? (
              <ConfirmButton
                onConfirm={() => {
                  deleteGalleryPhoto(cur.id!);
                  setOpen(null);
                  notify({ tone: 'active', title: 'Foto borrada', body: `Se sacó la del ${fmtDay(cur.date)}.` });
                }}
              >
                Borrar esta foto
              </ConfirmButton>
            ) : (
              <p className="text-center text-[0.625rem] uppercase tracking-[0.15em] text-dim">Foto de control: se cambia en «Foto de control».</p>
            )}
          </div>
        )}
      </Sheet>
    </HudFrame>
  );
}
