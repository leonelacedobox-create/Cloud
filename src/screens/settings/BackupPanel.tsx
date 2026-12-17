import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { KV } from '@/components/ui/KV';
import { APP_NAME, APP_VERSION, STORAGE_KEYS } from '@/config/app';
import { backupFilename, backupSummary, buildBackup } from '@/core/backup/backup';
import { getLocalStorage } from '@/core/storage/localStore';
import { fmtBytes } from '@/core/storage/usage';
import { flushAllStores, useStore } from '@/core/storage/persisted';
import { dayKey, daysBetween, fmtDay } from '@/core/time/dates';
import { downloadBlob } from '@/core/share/cards';
import { markBackup, uiStore } from '@/state/ui';
import { ImportAction } from './ImportAction';
import { AutoCopies } from './AutoCopies';
import { UndoImport } from './UndoImport';

/** Días sin respaldo a partir de los cuales se alerta. */
const STALE_DAYS = 7;

/** Exporta todos los datos a un .json (perfil, pesos, comidas, carreras, fotos…). */
export function BackupPanel() {
  const { lastBackup } = useStore(uiStore);
  const [msg, setMsg] = useState<string | null>(null);
  const storage = getLocalStorage();
  const today = dayKey();
  const age = lastBackup ? daysBetween(dayKey(new Date(lastBackup)), today) : null;
  const stale = age === null || age >= STALE_DAYS;

  const exportNow = async () => {
    if (!storage) return setMsg('Almacenamiento no disponible.');
    flushAllStores();
    const now = new Date();
    const b = buildBackup(storage, STORAGE_KEYS, { app: APP_NAME, version: APP_VERSION, now });
    const json = JSON.stringify(b);
    const blob = new Blob([json], { type: 'application/json' });
    const name = backupFilename(dayKey(now));
    const file = new File([blob], name, { type: 'application/json' });
    const nav = navigator as Navigator & { canShare?: (d: ShareData) => boolean };
    let how = 'Descargado';
    try {
      if (nav.share && nav.canShare?.({ files: [file] })) {
        await nav.share({ files: [file], title: name });
        how = 'Compartido';
      } else downloadBlob(blob, name);
    } catch (e) {
      if (e instanceof DOMException && e.name === 'AbortError') return setMsg('Cancelado.');
      downloadBlob(blob, name);
    }
    markBackup(now.toISOString());
    const s = backupSummary(b);
    setMsg(`✔ ${how}: ${fmtBytes(json.length)} · ${s.weights} pesajes · ${s.runs} carreras · ${s.days} día${s.days === 1 ? "" : "s"}`);
  };

  return (
    <HudFrame label="Respaldo" accent={stale ? 'alert' : 'ok'}>
      <dl>
        <KV k="Último respaldo" v={lastBackup ? fmtDay(dayKey(new Date(lastBackup))) : 'Nunca'} tone={stale ? 'text-alert' : 'text-ok'} />
        <KV k="Antigüedad" v={age === null ? '—' : `${age} día${age === 1 ? '' : 's'}`} tone={stale ? 'text-alert' : 'text-ink'} />
      </dl>
      <p className="mt-3 text-[10px] uppercase leading-relaxed tracking-[0.12em] text-dim">
        Todo vive en este teléfono. Si borrás el navegador o lo perdés, perdés la misión. Exportá un .json cada semana.
      </p>
      <Button className="mt-3" size="lg" onClick={exportNow}>
        Exportar respaldo .json
      </Button>
      {msg && <p className="mt-2 text-[10px] font-bold uppercase tracking-[0.15em] text-ok">{msg}</p>}
      <ImportAction className="mt-3">Importar respaldo .json</ImportAction>
      <UndoImport />
      <AutoCopies />
    </HudFrame>
  );
}
