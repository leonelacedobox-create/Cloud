import { useRef, useState, type ReactNode } from 'react';
import { compressImage, type CompressOptions } from '@/core/media/image';
import { Button } from './Button';

interface Props {
  onPicked: (dataUrl: string) => void;
  options: CompressOptions;
  children: ReactNode;
  capture?: 'user' | 'environment';
  tone?: 'active' | 'ghost';
}

/** Selector de imagen (galería o cámara) con compresión local. */
export function PhotoPicker({ onPicked, options, children, capture, tone = 'active' }: Props) {
  const ref = useRef<HTMLInputElement>(null);
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<string | null>(null);

  return (
    <>
      <input
        ref={ref}
        type="file"
        accept="image/*"
        capture={capture}
        className="hidden"
        onChange={async (e) => {
          const f = e.target.files?.[0];
          e.target.value = '';
          if (!f) return;
          setBusy(true);
          setErr(null);
          try {
            onPicked(await compressImage(f, options));
          } catch {
            setErr('No se pudo procesar la imagen.');
          } finally {
            setBusy(false);
          }
        }}
      />
      <Button tone={tone} disabled={busy} onClick={() => ref.current?.click()}>
        {busy ? 'Procesando…' : children}
      </Button>
      {err && <p className="mt-2 text-[0.6875rem] uppercase text-alert">{err}</p>}
    </>
  );
}
