import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { HoldButton } from '@/components/ui/HoldButton';
import { COMPACT_AFTER_DAYS, COMPACT_TOL_M } from '@/core/run/compact';
import { LOCAL_BUDGET_BYTES, storageFraction, type StorageLevel } from '@/core/storage/budget';
import { useStore } from '@/core/storage/persisted';
import { fmtBytes } from '@/core/storage/usage';
import { runsStore } from '@/state/runs';
import { compactCandidates, compactOldRuns, storageUsage } from '@/state/storage';
import { photoTotals, SLOT_LABEL, type PhotoSlot } from '@/core/media/budget';
import { galleryStore } from '@/state/gallery';
import { photosStore } from '@/state/photos';
import { recompressPhotos, storedPhotos } from '@/state/media';
import { pct as fmtPct } from '@/core/format/number';

const TONE: Record<StorageLevel, { bar: string; text: string; accent: 'line' | 'active' | 'alert' }> = {
  ok: { bar: 'bg-ok', text: 'text-ok', accent: 'line' },
  warn: { bar: 'bg-active', text: 'text-active', accent: 'active' },
  full: { bar: 'bg-alert', text: 'text-alert', accent: 'alert' },
};
const VERDICT: Record<StorageLevel, string> = {
  ok: 'Sobra lugar.',
  warn: 'Más de la mitad usada. Exportá un respaldo y compactá.',
  full: 'Casi lleno: lo próximo que anotes puede no guardarse. Compactá ya.',
};

/** Cuánto ocupa la misión en el teléfono y cómo liberar lugar sin perder nada que importe. */
export function StoragePanel() {
  useStore(runsStore); // se recalcula al cambiar las carreras (compactar, guardar)
  useStore(photosStore);
  useStore(galleryStore);
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const [pmsg, setPmsg] = useState<{ ok: boolean; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const pt = photoTotals(storedPhotos());
  const u = storageUsage();
  const pct = Math.min(1, storageFraction(u.total));
  const tone = TONE[u.level];
  const cand = compactCandidates();

  const compact = () => {
    const r = compactOldRuns();
    setMsg(r.ok ? { ok: true, text: r.touched ? `✔ ${r.touched} carreras compactadas · −${fmtBytes(r.savedBytes)}` : 'Nada para compactar.' } : { ok: false, text: r.error });
  };

  const shrink = async () => {
    setBusy(true);
    setPmsg(null);
    const r = await recompressPhotos({ all: true });
    setBusy(false);
    if (!r.ok) return setPmsg({ ok: false, text: r.error });
    if (!r.touched) return setPmsg({ ok: true, text: r.failed ? `Ninguna achicada · ${r.failed} no se pudieron leer.` : 'Ya están al mínimo: nada que ganar.' });
    const pc = Math.round((1 - r.after / r.before) * 100);
    setPmsg({ ok: true, text: `✔ ${r.touched} foto${r.touched === 1 ? '' : 's'} · ${fmtBytes(r.before)} → ${fmtBytes(r.after)} (−${pc} %) · queda copia para deshacer` });
  };

  return (
    <HudFrame label="Almacenamiento" accent={tone.accent}>
      <div className="flex items-baseline justify-between gap-2">
        <span className={`text-2xl font-black tabular-nums ${tone.text}`}>{fmtPct(pct * 100)}</span>
        <span className="text-xs tabular-nums text-dim">
          {fmtBytes(u.total)} de {fmtBytes(LOCAL_BUDGET_BYTES)}
        </span>
      </div>
      <div className="mt-2 h-2 bg-line" role="meter" aria-label="Almacenamiento usado" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(pct * 100)}>
        <div className={`h-full ${tone.bar}`} style={{ width: `${pct * 100}%` }} />
      </div>
      <p className={`mt-2 text-xs uppercase leading-relaxed tracking-[0.12em] ${u.level === 'ok' ? 'text-dim' : tone.text}`}>{VERDICT[u.level]}</p>
      <dl className="mt-3 grid grid-cols-2 gap-x-4 gap-y-1">
        {u.parts.slice(0, 6).map((p) => (
          <div key={p.name} className="flex justify-between gap-2 border-b border-line py-1">
            <dt className="text-[0.625rem] uppercase tracking-[0.15em] text-dim">{p.label}</dt>
            <dd className="text-[0.6875rem] font-bold tabular-nums text-ink">{fmtBytes(p.bytes)}</dd>
          </div>
        ))}
      </dl>
      <p className="mt-3 text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
        Compactar simplifica a {COMPACT_TOL_M} m las rutas de más de {COMPACT_AFTER_DAYS / 30} meses: en el mapa se ven igual y ocupan la mitad. Distancia,
        tiempos, parciales y récords no cambian.
      </p>
      {cand > 0 ? (
        <HoldButton tone="active" onConfirm={compact} className="mt-3 w-full">
          {cand === 1 ? 'Compactar 1 carrera vieja' : `Compactar ${cand} carreras viejas`}
        </HoldButton>
      ) : (
        !msg && <p className="mt-3 text-xs font-bold uppercase tracking-[0.15em] text-dim">Nada para compactar.</p>
      )}
      {msg && (
        <p role="status" className={`mt-2 text-xs font-bold uppercase tracking-[0.12em] ${msg.ok ? 'text-ok' : 'text-alert'}`}>
          {msg.text}
        </p>
      )}
      {pt.count > 0 && (
        <div className="mt-4 border-t border-line pt-3" data-photos>
          <p className="hud-label">Fotos · {pt.count} · {fmtBytes(pt.bytes)}</p>
          <dl className="mt-1 grid grid-fit-36 gap-x-4">
            {(Object.keys(pt.bySlot) as PhotoSlot[])
              .filter((k) => pt.bySlot[k].count > 0)
              .map((k) => (
                <div key={k} className="flex justify-between gap-2 border-b border-line py-1">
                  <dt className="text-[0.625rem] uppercase tracking-[0.15em] text-dim">
                    {SLOT_LABEL[k]} ×{pt.bySlot[k].count}
                  </dt>
                  <dd className="whitespace-nowrap text-[0.6875rem] font-bold tabular-nums text-ink">{fmtBytes(pt.bySlot[k].bytes)}</dd>
                </div>
              ))}
          </dl>
          <p className={`mt-2 text-xs uppercase leading-relaxed tracking-[0.12em] ${pt.over ? 'text-active' : 'text-dim'}`}>
            {pt.over ? `${pt.over} pasada${pt.over === 1 ? '' : 's'} de su tope. ` : ''}Recomprimir pasa todo a WebP donde se puede, con el tope de cada
            clase y sin metadatos (ni ubicación); solo reemplaza si ahorra 10 % o más.
          </p>
          <HoldButton tone="active" onConfirm={shrink} className="mt-2 w-full">
            {busy ? 'Comprimiendo…' : 'Recomprimir fotos'}
          </HoldButton>
          <div role="status">
            {pmsg && <p className={`mt-2 text-xs font-bold uppercase leading-relaxed tracking-[0.12em] ${pmsg.ok ? 'text-ok' : 'text-alert'}`}>{pmsg.text}</p>}
          </div>
        </div>
      )}
    </HudFrame>
  );
}
