import { useEffect, useState } from 'react';
import { Button } from '@/components/ui/Button';
import { Sheet } from '@/components/ui/Sheet';
import { downloadBlob, renderCard, shareOrDownload, type CardSpec } from '@/core/share/cards';

interface Props {
  open: boolean;
  onClose: () => void;
  spec: () => CardSpec;
  filename: string;
  title: string;
}

/** Genera la tarjeta PNG, la muestra y permite compartirla o descargarla. */
export function ShareSheet({ open, onClose, spec, filename, title }: Props) {
  return (
    <Sheet open={open} onClose={onClose} title={title}>
      {open && <Preview spec={spec} filename={filename} title={title} />}
    </Sheet>
  );
}

function Preview({ spec, filename, title }: { spec: () => CardSpec; filename: string; title: string }) {
  const [blob, setBlob] = useState<Blob | null>(null);
  const [url, setUrl] = useState<string | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [msg, setMsg] = useState<string | null>(null);

  useEffect(() => {
    let alive = true;
    let u: string | null = null;
    renderCard(spec())
      .then((b) => {
        if (!alive) return;
        u = URL.createObjectURL(b);
        setBlob(b);
        setUrl(u);
      })
      .catch((e: unknown) => alive && setErr(e instanceof Error ? e.message : 'Error al generar'));
    return () => {
      alive = false;
      if (u) URL.revokeObjectURL(u);
    };
    // La tarjeta se genera una vez por apertura.
  }, []);

  const share = async () => {
    if (!blob) return;
    const r = await shareOrDownload(blob, filename, title);
    setMsg(r === 'shared' ? '✔ Compartida' : r === 'downloaded' ? '✔ Descargada' : null);
  };

  return (
    <div className="flex flex-col gap-3">
      <div className="mx-auto aspect-[4/5] w-full max-w-72 border border-line bg-void">
        {url ? <img src={url} alt="Vista previa de la tarjeta" className="size-full" /> : <p className="flex size-full items-center justify-center text-[0.625rem] uppercase tracking-[0.25em] text-dim">{err ?? 'Generando…'}</p>}
      </div>
      <Button size="lg" onClick={share} className={blob ? '' : 'opacity-50'}>
        Compartir
      </Button>
      <Button tone="ghost" onClick={() => blob && downloadBlob(blob, filename)}>
        Descargar PNG
      </Button>
      {msg && <p className="text-center text-[0.625rem] font-bold uppercase tracking-[0.2em] text-ok">{msg}</p>}
    </div>
  );
}
