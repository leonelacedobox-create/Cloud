/**
 * Bóveda local en IndexedDB para copias grandes (respaldo previo a importar, copias automáticas).
 * No compite con la cuota de localStorage (~5 MB) donde vive la app. Si IndexedDB no está
 * disponible (modo privado viejo, WebView), todo devuelve null/false y la app sigue andando.
 */
const DB = 'dos-vault';
const STORE = 'kv';

let dbp: Promise<IDBDatabase | null> | null = null;

function db(): Promise<IDBDatabase | null> {
  if (dbp) return dbp;
  dbp = new Promise((resolve) => {
    try {
      if (typeof indexedDB === 'undefined') return resolve(null);
      const req = indexedDB.open(DB, 1);
      req.onupgradeneeded = () => req.result.createObjectStore(STORE);
      req.onsuccess = () => resolve(req.result);
      req.onerror = () => resolve(null);
      req.onblocked = () => resolve(null);
    } catch {
      resolve(null);
    }
  });
  return dbp;
}

function run<T>(mode: IDBTransactionMode, fn: (s: IDBObjectStore) => IDBRequest<T>): Promise<T | null> {
  return db().then(
    (d) =>
      new Promise<T | null>((resolve) => {
        if (!d) return resolve(null);
        try {
          const tx = d.transaction(STORE, mode);
          const req = fn(tx.objectStore(STORE));
          tx.oncomplete = () => resolve(req.result ?? null);
          tx.onerror = () => resolve(null);
          tx.onabort = () => resolve(null);
        } catch {
          resolve(null);
        }
      }),
  );
}

export async function vaultPut(key: string, value: unknown): Promise<boolean> {
  return (await run('readwrite', (s) => s.put(value, key))) !== null;
}

export function vaultGet<T>(key: string): Promise<T | null> {
  return run<T>('readonly', (s) => s.get(key) as IDBRequest<T>);
}

export async function vaultDel(key: string): Promise<void> {
  await run('readwrite', (s) => s.delete(key));
}

export async function vaultKeys(): Promise<string[]> {
  return ((await run('readonly', (s) => s.getAllKeys())) ?? []).map(String);
}

/** Hay bóveda (IndexedDB abre): sin ella no hay copias automáticas ni de emergencia. */
export const vaultAvailable = async (): Promise<boolean> => (await db()) !== null;
