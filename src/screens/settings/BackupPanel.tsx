import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { KV } from '@/components/ui/KV';
import { BACKUP_STALE_DAYS, backupFilename, fingerprint, type Backup } from '@/core/backup/backup';
import { backupContents } from '@/core/backup/contents';
import { fmtBytes } from '@/core/storage/usage';
import { useStore } from '@/core/storage/persisted';
import { dayKey, daysBetween, fmtDay } from '@/core/time/dates';
import { downloadBlob } from '@/core/share/cards';
import { currentBackup, verifyExport, type ExportCheck } from '@/state/backup';
import { markBackup, uiStore } from '@/state/ui';
import { ImportAction } from './ImportAction';
import { AutoCopies } from './AutoCopies';
import { UndoImport } from './UndoImport';

const hhmm = (d: Date) => `${String(d.getHours()).padStart(2, '0')}${String(d.getMinutes()).padStart(2, '0')}`;

type Result = { kind: 'done'; how: string; bytes: number; sections: number; fp: string | null; check: ExportCheck } | { kind: 'msg'; text: string; bad?: boolean };

/** Exporta todos los datos a un .json (perfil, pesos, comidas, carreras, fotos…), verificado antes de entregarlo. */
export function BackupPanel() {
  const { lastBackup } = useStore(uiStore);
  const [res, setRes] = useState<Result | null>(null);
  const [shown, setShown] = useState<Backup | null>(null);
  const today = dayKey();
  const age = lastBackup ? daysBetween(dayKey(new Date(lastBackup)), today) : null;
  const stale = age === null || age >= BACKUP_STALE_DAYS;

  const exportNow = async () => {
    const now = new Date();
    const b = currentBackup(now);
    if (!b) return setRes({ kind: 'msg', text: 'Almacenamiento no disponible.', bad: true });
    const json = JSON.stringify(b);
    const check = verifyExport(json);
    const blob = new Blob([json], { type: 'application/json' });
    const name = backupFilename(dayKey(now), hhmm(now), b.sim === true);
    const file = new File([blob], name, { type: 'application/json' });
    const nav = navigator as Navigator & { canShare?: (d: ShareData) => boolean };
    let how = 'Descargado';
    try {
      if (nav.share && nav.canShare?.({ files: [file] })) {
        await nav.share({ files: [file], title: name });
        how = 'Compartido';
      } else downloadBlob(blob, name);
    } catch (e) {
      if (e instanceof DOMException && e.name === 'AbortError') return setRes({ kind: 'msg', text: 'Cancelado.' });
      downloadBlob(blob, name);
    }
    markBackup(now.toISOString());
    if (shown) setShown(b);
    setRes({ kind: 'done', how, bytes: blob.size, sections: Object.keys(b.keys).length, fp: fingerprint(b.sum), check });
  };

  return (
    <HudFrame label="Respaldo" accent={stale ? 'alert' : 'ok'}>
      <dl>
        <KV k="Último respaldo" v={lastBackup ? fmtDay(dayKey(new Date(lastBackup))) : 'Nunca'} tone={stale ? 'text-alert' : 'text-ok'} />
        <KV k="Antigüedad" v={age === null ? '—' : `${age} día${age === 1 ? '' : 's'}`} tone={stale ? 'text-alert' : 'text-ink'} />
      </dl>
      <p className="mt-3 text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
        Todo vive en este teléfono. Si borrás el navegador o lo perdés, perdés la misión. Exportá un .json cada semana.
      </p>
      <Button className="mt-3" size="lg" onClick={exportNow}>
        Exportar respaldo .json
      </Button>
      <div role="status">{res && <ExportResult r={res} />}</div>
      <button
        type="button"
        aria-expanded={shown !== null}
        aria-controls="backup-contents"
        onClick={() => setShown(shown ? null : currentBackup())}
        className="mt-2 min-h-11 text-[0.625rem] font-bold uppercase tracking-[0.18em] text-dim hover:text-ink"
      >
        {shown ? '▾' : '▸'} Qué incluye el respaldo
      </button>
      {shown && <Contents id="backup-contents" b={shown} />}
      <ImportAction className="mt-3">Importar respaldo .json</ImportAction>
      <UndoImport />
      <AutoCopies />
    </HudFrame>
  );
}

function ExportResult({ r }: { r: Result }) {
  if (r.kind === 'msg') return <p className={`mt-2 text-[0.625rem] font-bold uppercase tracking-[0.15em] ${r.bad ? 'text-alert' : 'text-dim'}`}>{r.text}</p>;
  const ok = r.check.ok;
  return (
    <div className={`mt-2 border-l-2 pl-2 ${ok ? 'border-ok' : 'border-alert'}`} data-export={ok ? 'ok' : 'bad'}>
      <p className={`text-[0.625rem] font-bold uppercase tracking-[0.15em] ${ok ? 'text-ok' : 'text-alert'}`}>
        {ok ? '✔' : '⚠'} {r.how} · {fmtBytes(r.bytes)} · {r.sections} secciones · {ok ? 'verificado' : 'con fallas'}
      </p>
      {r.fp && (
        <p className="mt-1 text-[0.625rem] uppercase tracking-[0.15em] text-dim">
          Huella <span className="font-bold tabular-nums tracking-[0.1em] text-ink">{r.fp}</span> · la vas a ver al importarlo
        </p>
      )}
      {!r.check.ok && (
        <ul className="mt-1 text-[0.625rem] uppercase leading-relaxed tracking-[0.12em] text-alert">
          {r.check.problems.map((p) => (
            <li key={p}>· {p}</li>
          ))}
        </ul>
      )}
    </div>
  );
}

/** Sección por sección, lo que se lleva el archivo (y lo que queda afuera). */
function Contents({ id, b }: { id: string; b: Backup | null }) {
  if (!b) return <p id={id} className="mt-1 text-xs text-alert">Almacenamiento no disponible.</p>;
  const list = backupContents(b);
  return (
    <div id={id} className="mt-1">
      <dl className="grid grid-fit-32 gap-x-4" aria-label="Contenido del respaldo">
        {list.map((s) => (
          <KV key={s.name} k={s.label} v={s.n === null ? '✔' : s.n} tone={s.n === 0 ? 'text-dim' : 'text-ink'} />
        ))}
      </dl>
      <p className="mt-2 text-[0.625rem] uppercase leading-relaxed tracking-[0.12em] text-dim">
        {list.length} secciones · fotos incluidas. Queda afuera lo que está en curso (carrera o rutina): terminala antes de exportar.
      </p>
    </div>
  );
}
