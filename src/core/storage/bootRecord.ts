import { STORAGE_KEYS } from '@/config/app';
import type { StorageLike } from './localStore';

/** Registro mínimo persistente del dispositivo. Base para migraciones futuras. */
export interface BootRecord {
  firstBoot: string; // ISO
  lastBoot: string; // ISO
  bootCount: number;
  version: string; // versión de la app en el último arranque
}

function isBootRecord(v: unknown): v is BootRecord {
  if (typeof v !== 'object' || v === null) return false;
  const r = v as Record<string, unknown>;
  return (
    typeof r.firstBoot === 'string' &&
    typeof r.lastBoot === 'string' &&
    typeof r.bootCount === 'number' &&
    Number.isFinite(r.bootCount) &&
    typeof r.version === 'string'
  );
}

/** Lo que dejó el arranque anterior (antes de registrar este). */
export function readBoot(storage: StorageLike): BootRecord | null {
  const raw = storage.getItem(STORAGE_KEYS.boot);
  if (!raw) return null;
  try {
    const parsed: unknown = JSON.parse(raw);
    return isBootRecord(parsed) ? parsed : null;
  } catch {
    return null; // dato corrupto → se trata como primer arranque
  }
}

/**
 * Registra un arranque y lo persiste. Devuelve null si no hay almacenamiento
 * utilizable (la UI lo marca como FALLA).
 */
export function registerBoot(
  storage: StorageLike | null,
  version: string,
  now: Date = new Date(),
): BootRecord | null {
  if (!storage) return null;
  try {
    const prev = readBoot(storage);
    const iso = now.toISOString();
    const next: BootRecord = {
      firstBoot: prev?.firstBoot ?? iso,
      lastBoot: iso,
      bootCount: (prev?.bootCount ?? 0) + 1,
      version,
    };
    storage.setItem(STORAGE_KEYS.boot, JSON.stringify(next));
    return next;
  } catch {
    return null;
  }
}
