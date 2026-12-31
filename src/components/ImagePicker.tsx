import { ImagePlus, Link, RotateCcw } from 'lucide-react';
import { useState } from 'react';
import type { Machine } from '../types/gym';
import { compressImage, importImageFromUrl } from '../utils/image';
import { MachineImage } from './MachineImage';

interface ImagePickerProps {
  machine: Machine;
  onChange: (imageUrl: string) => void;
}

/** Vista de la imagen con las opciones para cambiarla: foto, enlace o volver al dibujo. */
export function ImagePicker({ machine, onChange }: ImagePickerProps) {
  const [url, setUrl] = useState('');
  const [showUrl, setShowUrl] = useState(false);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);

  const run = async (task: () => Promise<string | null>) => {
    setBusy(true);
    setMessage(null);
    try {
      setMessage(await task());
    } catch (error) {
      setMessage(error instanceof Error ? error.message : 'No se pudo usar la imagen.');
    } finally {
      setBusy(false);
    }
  };

  const pickFile = (file: File) =>
    run(async () => {
      onChange(await compressImage(file));
      return null;
    });

  const applyUrl = () =>
    run(async () => {
      const image = await importImageFromUrl(url);
      onChange(image.imageUrl);
      setUrl('');
      setShowUrl(false);
      return image.savedOffline
        ? 'Imagen descargada: se verá también sin conexión.'
        : 'Ese sitio no permite descargar la imagen: solo se verá con conexión.';
    });

  return (
    <section>
      <MachineImage machine={machine} className="aspect-4/3 w-full rounded-2xl" />
      <div className="mt-3 grid grid-cols-2 gap-2">
        <label className="btn-secondary cursor-pointer has-focus-visible:outline-2 has-focus-visible:outline-cyan-400">
          <ImagePlus size={20} /> Subir foto
          <input
            type="file"
            accept="image/*"
            className="sr-only"
            disabled={busy}
            onChange={(event) => {
              const file = event.target.files?.[0];
              event.target.value = '';
              if (file) void pickFile(file);
            }}
          />
        </label>
        <button
          type="button"
          className="btn-secondary"
          aria-expanded={showUrl}
          onClick={() => setShowUrl(!showUrl)}
        >
          <Link size={20} /> Usar enlace
        </button>
      </div>
      {showUrl && (
        <div className="mt-2 flex gap-2">
          <input
            type="url"
            inputMode="url"
            className="field"
            aria-label="Enlace de la imagen"
            placeholder="https://…"
            value={url}
            onChange={(event) => setUrl(event.target.value)}
            onKeyDown={(event) => {
              if (event.key !== 'Enter') return;
              event.preventDefault();
              if (url.trim()) void applyUrl();
            }}
          />
          <button
            type="button"
            className="btn-primary"
            disabled={busy || !url.trim()}
            onClick={() => void applyUrl()}
          >
            Usar
          </button>
        </div>
      )}
      {machine.isCustomImage && (
        <button
          type="button"
          className="btn-secondary mt-2 w-full"
          onClick={() => {
            setMessage(null);
            onChange('');
          }}
        >
          <RotateCcw size={18} /> Quitar mi imagen
        </button>
      )}
      <p role="status" className="mt-2 text-sm text-amber-200 empty:hidden">
        {busy ? 'Procesando imagen…' : message}
      </p>
    </section>
  );
}
