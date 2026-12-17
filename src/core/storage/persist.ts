export interface StorageHealth {
  /** null = el navegador no expone la API */
  persisted: boolean | null;
  usage: number | null;
  quota: number | null;
}

type SM = { persisted?: () => Promise<boolean>; persist?: () => Promise<boolean>; estimate?: () => Promise<{ usage?: number; quota?: number }> };
const sm = (): SM | null => (typeof navigator !== 'undefined' && navigator.storage ? (navigator.storage as unknown as SM) : null);

/** Estado de la persistencia + uso/cuota del origen (localStorage + cachés del SW). */
export async function storageHealth(): Promise<StorageHealth> {
  const s = sm();
  const [persisted, est] = await Promise.all([
    s?.persisted ? s.persisted().catch(() => null) : Promise.resolve(null),
    s?.estimate ? s.estimate().catch(() => null) : Promise.resolve(null),
  ]);
  return { persisted, usage: est?.usage ?? null, quota: est?.quota ?? null };
}

/**
 * Pide almacenamiento persistente: el navegador no lo borra bajo presión de espacio.
 * Chrome lo concede solo (app instalada / sitio usado); Firefox pregunta.
 */
export async function requestPersist(): Promise<boolean | null> {
  const s = sm();
  if (!s?.persist) return null;
  try {
    return await s.persist();
  } catch {
    return null;
  }
}

/** Fracción de cuota usada (0–1) o null. */
export const quotaUse = (h: StorageHealth): number | null => (h.usage !== null && h.quota ? h.usage / h.quota : null);
