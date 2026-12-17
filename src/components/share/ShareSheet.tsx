import { useEffect, useState } from 'react';
import { Button } from '@/components/ui/Button';
import { Segmented } from '@/components/ui/Segmented';
import { Sheet } from '@/components/ui/Sheet';
import { CARD_FORMATS, downloadBlob, renderCard, shareOrDownload, type CardFormat, type CardSpec } from '@/core/share/cards';
import { useStore } from '@/core/storage/persisted';
import { themeOf } from '@/core/theme/themes';
import { setSetting, settingsStore } from '@/state/settings';

interface Props {
  open: boolean;
  onClose: () => void;
  spec: () => CardSpec;
  filename: string;
  title: string;
}

/** Nombre de archivo por formato: la historia lleva sufijo para no pisar al post. */
export const cardFileName = (base: string, f: CardFormat) => (f === 'story' ? base.replace(/\.png$/, '-historia.png') : base);

/** Genera la tarjeta PNG (post 4:5 o historia 9:16, con el tema activo), la muestra y permite compartirla o descargarla. */
export function ShareSheet({ open, onClose, spec, filename, title }: Props) {
  return (
    <Sheet open={open} onClose={onClose} title={title}>
      {open && <Preview spec={spec} filename={filename} title={title} />}
    </Sheet>
  );
}

function Preview({ spec, filename: base, title }: { spec: () => CardSpec; filename: string; title: string }) {
  const { cardFormat: format, theme } = useStore(settingsStore);
  const filename = cardFileName(base, format);
  const [blob, setBlob] = useState<Blob | null>(null);
  const [url, setUrl] = useState<string | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [msg, setMsg] = useState<string | null>(null);

  useEffect(() => {
    let alive = true;
    let u: string | null = null;
    setBlob(null);
    setUrl(null);
    setErr(null);
    setMsg(null);
    renderCard(spec(), { format, look: themeOf(theme) })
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
    // Se regenera al cambiar formato o tema, no en cada render del padre.
  }, [format, theme]);

  const share = async () => {
    if (!blob) return;
    const r = await shareOrDownload(blob, filename, title);
    setMsg(r === 'shared' ? '✔ Compartida' : r === 'downloaded' ? '✔ Descargada' : null);
  };

  return (
    <div className="flex flex-col gap-3">
      <Segmented full label="Formato de la tarjeta" value={format} options={CARD_FORMATS} onChange={(v) => setSetting('cardFormat', v)} />
      <div className={`mx-auto w-full border border-line bg-void ${format === 'story' ? 'aspect-[9/16] max-w-52' : 'aspect-[4/5] max-w-72'}`}>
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
