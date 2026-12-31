import { useState } from 'react';
import type { Machine } from '../types/gym';
import { MachineIllustration } from './MachineIllustrations';

interface MachineImageProps {
  machine: Pick<Machine, 'id' | 'name' | 'imageUrl' | 'isCustomImage'>;
  className?: string;
}

/**
 * Imagen de una máquina: la del usuario si existe; si no hay o no se puede
 * cargar (p. ej. una URL externa sin conexión), la ilustración SVG.
 */
export function MachineImage({ machine, className }: MachineImageProps) {
  const [failedUrl, setFailedUrl] = useState<string | null>(null);

  if (machine.isCustomImage && machine.imageUrl && machine.imageUrl !== failedUrl) {
    return (
      <img
        src={machine.imageUrl}
        alt={machine.name}
        className={className}
        style={{ objectFit: 'cover' }}
        onError={() => setFailedUrl(machine.imageUrl)}
      />
    );
  }
  return <MachineIllustration machineId={machine.id} className={className} />;
}
