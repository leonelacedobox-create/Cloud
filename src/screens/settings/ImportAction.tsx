import { useRef, useState, type ChangeEvent, type ReactNode } from 'react';
import { Button } from '@/components/ui/Button';
import { inspectBackupFile, type Inspection } from '@/state/backup';
import { ImportSheet } from './ImportSheet';

/** Botón que abre el selector de archivo y muestra la vista previa del respaldo. */
export function ImportAction({ children, className = '' }: { children: ReactNode; className?: string }) {
  const [ins, setIns] = useState<Inspection | null>(null);
  const file = useRef<HTMLInputElement>(null);

  const pick = () => {
    setIns(null);
    file.current?.click();
  };
  const onFile = async (e: ChangeEvent<HTMLInputElement>) => {
    const f = e.target.files?.[0];
    e.target.value = ''; // permite elegir el mismo archivo otra vez
    if (f) setIns(await inspectBackupFile(f));
  };

  return (
    <>
      <Button className={className} tone="ghost" onClick={pick}>
        {children}
      </Button>
      <input ref={file} type="file" accept="application/json,.json" className="hidden" onChange={onFile} aria-label="Archivo de respaldo" tabIndex={-1} />
      {ins && <ImportSheet ins={ins} onClose={() => setIns(null)} onPickAnother={pick} />}
    </>
  );
}
