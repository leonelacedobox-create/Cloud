/** Subconjunto de Storage que usamos: permite inyectar un falso en tests. */
export type StorageLike = Pick<Storage, 'getItem' | 'setItem' | 'removeItem'>;

/**
 * Devuelve localStorage si se puede LEER. No prueba escribiendo: con la cuota llena hasta el último byte la sonda
 * fallaba, todos los stores leían vacío y la app arrancaba en el onboarding con los datos intactos en disco.
 * Cada escritura atrapa su propio error (cuota, Safari privado viejo) y lo avisa.
 */
export function getLocalStorage(): StorageLike | null {
  try {
    const ls = window.localStorage;
    ls.getItem('__dos_probe__');
    return ls;
  } catch {
    return null;
  }
}
