/** Subconjunto de Storage que usamos: permite inyectar un falso en tests. */
export type StorageLike = Pick<Storage, 'getItem' | 'setItem' | 'removeItem'>;

/**
 * Devuelve localStorage si está disponible y es escribible.
 * Safari en modo privado / WebViews restringidas pueden lanzar al escribir.
 */
export function getLocalStorage(): StorageLike | null {
  try {
    const ls = window.localStorage;
    const probe = '__dos_probe__';
    ls.setItem(probe, '1');
    ls.removeItem(probe);
    return ls;
  } catch {
    return null;
  }
}
