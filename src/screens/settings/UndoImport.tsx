import { useEffect, useState } from 'react';
import { Button } from '@/components/ui/Button';
import { HoldButton } from '@/components/ui/HoldButton';
import type { ImportCounts } from '@/core/backup/restore';
import { dayKey, fmtDay } from '@/core/time/dates';
import { discardPreImport, preImportInfo, undoImport } from '@/state/backup';

type Info = { at: string; counts: ImportCounts; empty: boolean };

const hhmm = (d: Date) => `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;

/** Copia de lo que había antes de la última importación: deshacer o descartar. */
export function UndoImport() {
  const [info, setInfo] = useState<Info | null>(null);
  const [err, setErr] = useState<string | null>(null);

  useEffect(() => {
    let alive = true;
    void preImportInfo().then((i) => alive && setInfo(i));
    return () => {
      alive = false;
    };
  }, []);

  const undo = async () => {
    setErr(null);
    const r = await undoImport();
    if (!r.ok) setErr(r.error);
  };

  if (!info) return null;
  const d = new Date(info.at);
  const what = info.empty ? 'Teléfono vacío (antes del alta)' : `${info.counts.weights} pesajes · ${info.counts.runs} carreras · ${info.counts.days} días`;

  return (
    <div className="mt-4 border border-active/40 p-3" role="group" aria-label="Copia previa a importar">
      <p className="hud-label text-active">Copia previa a importar</p>
      <p className="mt-1 text-xs tabular-nums text-ink">
        {fmtDay(dayKey(d))} {hhmm(d)}
      </p>
      <p className="text-[0.625rem] uppercase tracking-[0.12em] text-dim">{what}</p>
      <HoldButton className="mt-3" tone="active" onConfirm={undo}>
        Mantener para deshacer
      </HoldButton>
      <Button className="mt-2" tone="ghost" onClick={() => void discardPreImport().then(() => setInfo(null))}>
        Descartar copia
      </Button>
      {err && <p className="mt-2 text-xs font-bold uppercase tracking-[0.1em] text-alert">✕ {err}</p>}
    </div>
  );
}
