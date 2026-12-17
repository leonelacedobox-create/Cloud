/** Acepta coma o punto decimal (teclado móvil en español). */
export function parseDecimal(s: string): number | null {
  const t = s.trim().replace(',', '.');
  if (!/^\d+(\.\d+)?$/.test(t)) return null;
  const n = Number(t);
  return Number.isFinite(n) ? n : null;
}

export const kg = (n: number, d = 1) => `${n.toFixed(d)} KG`;

export const signed = (n: number, d = 1) => `${n > 0 ? '+' : n < 0 ? '−' : '±'}${Math.abs(n).toFixed(d)}`;
