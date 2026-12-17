import { HudFrame } from '@/components/hud/HudFrame';
import { PhotoPicker } from '@/components/ui/PhotoPicker';
import { useStore } from '@/core/storage/persisted';
import { dayKey, fmtDay, type DayKey } from '@/core/time/dates';
import { photosStore, setControlPhoto, type Photo } from '@/state/photos';
import type { WeightEntry } from '@/state/weights';

/** Peso registrado en (o antes de) esa fecha. */
export function weightAt(entries: readonly WeightEntry[], date: DayKey, fallback: number): number {
  let kg = fallback;
  for (const e of entries) if (e.date <= date) kg = e.kg;
  return kg;
}

const OPTS = { max: 720, quality: 0.7 } as const;

function Slot({
  title,
  photo,
  kg,
  onPick,
  tone,
}: {
  title: string;
  photo: Photo | null;
  kg: number | null;
  onPick: (u: string) => void;
  tone: 'line' | 'active';
}) {
  return (
    <div className="flex min-w-0 flex-col gap-2">
      <p className={`text-[10px] font-bold uppercase tracking-[0.25em] ${tone === 'active' ? 'text-active' : 'text-dim'}`}>{title}</p>
      <div className="relative aspect-[3/4] overflow-hidden border border-line bg-void">
        {photo ? (
          <img src={photo.dataUrl} alt={title} className="size-full object-cover" draggable={false} />
        ) : (
          <div className="flex size-full items-center justify-center text-[10px] uppercase tracking-[0.25em] text-mute">[ Sin foto ]</div>
        )}
        {photo && (
          <div className="absolute inset-x-0 bottom-0 flex justify-between bg-void/80 px-2 py-1 text-[10px] tabular-nums">
            <span className="text-dim">{fmtDay(photo.date)}</span>
            {kg !== null && <span className="font-bold text-ink">{kg.toFixed(1)} KG</span>}
          </div>
        )}
      </div>
      <PhotoPicker options={OPTS} capture="environment" tone="ghost" onPicked={onPick}>
        {photo ? 'Reemplazar' : 'Cargar'}
      </PhotoPicker>
    </div>
  );
}

/** Comparativa lado a lado: Día 1 vs Actualidad. */
export function ControlPhotos({ entries, startKg }: { entries: readonly WeightEntry[]; startKg: number }) {
  const { day1, current } = useStore(photosStore);
  const diff = day1 && current ? weightAt(entries, current.date, startKg) - weightAt(entries, day1.date, startKg) : null;

  return (
    <HudFrame label="Foto de control" accent="line">
      <div className="grid grid-cols-2 gap-3">
        <Slot
          title="Día 1"
          photo={day1}
          kg={day1 ? weightAt(entries, day1.date, startKg) : null}
          tone="line"
          onPick={(u) => setControlPhoto('day1', { dataUrl: u, date: dayKey() })}
        />
        <Slot
          title="Actualidad"
          photo={current}
          kg={current ? weightAt(entries, current.date, startKg) : null}
          tone="active"
          onPick={(u) => setControlPhoto('current', { dataUrl: u, date: dayKey() })}
        />
      </div>
      {diff !== null && (
        <p className={`mt-3 text-center text-sm font-bold uppercase tracking-[0.15em] ${diff < 0 ? 'text-ok' : 'text-alert'}`}>
          Diferencia: {diff > 0 ? '+' : diff < 0 ? '−' : '±'}
          {Math.abs(diff).toFixed(1)} KG
        </p>
      )}
      <p className="mt-2 text-[10px] uppercase tracking-[0.15em] text-dim">Misma luz, misma pose, misma hora. Sin trampas.</p>
    </HudFrame>
  );
}
