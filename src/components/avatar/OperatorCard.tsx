import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { PhotoPicker } from '@/components/ui/PhotoPicker';
import { Sheet } from '@/components/ui/Sheet';
import { useStore } from '@/core/storage/persisted';
import { photosStore, setAvatar } from '@/state/photos';
import { Avatar } from './Avatar';

interface Props {
  currentKg: number;
  remainingKg: number;
}

/** Tarjeta de operador: avatar + datos clave. Tocar el avatar para cambiarlo. */
export function OperatorCard({ currentKg, remainingKg }: Props) {
  const { avatar } = useStore(photosStore);
  const [open, setOpen] = useState(false);

  return (
    <HudFrame label="Operador" accent="line">
      <div className="flex items-center gap-4">
        <button type="button" onClick={() => setOpen(true)} aria-label="Cambiar avatar">
          <Avatar src={avatar} />
        </button>
        <dl className="flex-1 space-y-2">
          <div>
            <dt className="text-[9px] uppercase tracking-[0.25em] text-dim">Peso actual</dt>
            <dd className="text-2xl font-bold tabular-nums">{currentKg.toFixed(1)}<span className="ml-1 text-xs text-dim">KG</span></dd>
          </div>
          <div>
            <dt className="text-[9px] uppercase tracking-[0.25em] text-dim">Faltan</dt>
            <dd className={`text-lg font-bold tabular-nums ${remainingKg > 0 ? 'text-alert' : 'text-ok'}`}>
              {remainingKg.toFixed(1)} KG
            </dd>
          </div>
        </dl>
      </div>
      <Sheet open={open} onClose={() => setOpen(false)} title="Avatar táctico">
        <div className="flex flex-col items-center gap-4">
          <Avatar src={avatar} size={160} />
          <PhotoPicker
            options={{ max: 256, quality: 0.8, square: true }}
            onPicked={(u) => {
              setAvatar(u);
              setOpen(false);
            }}
          >
            {avatar ? 'Cambiar foto' : 'Subir foto'}
          </PhotoPicker>
          {avatar && (
            <Button tone="ghost" onClick={() => setAvatar(null)}>
              Quitar foto
            </Button>
          )}
        </div>
      </Sheet>
    </HudFrame>
  );
}
