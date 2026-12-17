import { checkSum, sectionCount, type Backup, type SumCheck } from './backup';
import { KEY_LABEL } from './restore';

export interface Section {
  name: string;
  label: string;
  /** elementos (pesajes, carreras, días…); null = configuración, va entera */
  n: number | null;
}

const ORDER = Object.keys(KEY_LABEL);
const rank = (name: string) => {
  const i = ORDER.indexOf(name);
  return i < 0 ? ORDER.length : i;
};

/** Qué trae un respaldo, sección por sección, en el orden de siempre (las desconocidas al final). */
export function backupContents(b: Pick<Backup, 'keys'>): Section[] {
  return Object.keys(b.keys)
    .sort((x, y) => rank(x) - rank(y) || x.localeCompare(y))
    .map((name) => ({ name, label: KEY_LABEL[name] ?? name, n: sectionCount(name, b.keys[name]) }));
}

/**
 * Secciones cuyo conteo no coincide con el que anotó el teléfono al exportar (archivo cortado o editado).
 * Sin `items` (respaldo anterior a v0.0.81) no hay con qué comparar.
 */
export function itemsMismatch(b: Pick<Backup, 'keys' | 'items'>): string[] {
  if (!b.items) return [];
  const names = new Set([...Object.keys(b.items), ...Object.keys(b.keys).filter((k) => sectionCount(k, b.keys[k]) !== null)]);
  return [...names].filter((k) => (b.items?.[k] ?? -1) !== (k in b.keys ? sectionCount(k, b.keys[k]) : -1)).map((k) => KEY_LABEL[k] ?? k);
}

export interface Integrity {
  sum: SumCheck;
  /** secciones con conteo distinto al anotado */
  short: string[];
}

/** Revisión de integridad de un respaldo leído: huella y conteos. */
export const integrityOf = (b: Pick<Backup, 'keys' | 'items' | 'sum'>): Integrity => ({ sum: checkSum(b), short: itemsMismatch(b) });
