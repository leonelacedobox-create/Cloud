/** Acepta coma o punto decimal (teclado móvil en español). */
export function parseDecimal(s: string): number | null {
  const t = s.trim().replace(',', '.');
  if (!/^\d+(\.\d+)?$/.test(t)) return null;
  const n = Number(t);
  return Number.isFinite(n) ? n : null;
}

/**
 * Número para mostrar, en formato argentino y igual en todos los navegadores: coma decimal y punto de miles.
 * dec(1234.56) → "1.234,6" · dec(6.012, 2) → "6,01" · dec(-0.5) → "−0,5" (signo menos tipográfico, como el resto de la app)
 * · dec(-0.01) → "0,0" (sin «menos cero»). Sin número → "—".
 * Única forma de mostrar decimales en la app: `toFixed` queda para datos, SVG y archivos.
 */
export function dec(n: number, d = 1): string {
  if (!Number.isFinite(n)) return '—';
  let s = n.toFixed(d);
  if (/^-0(\.0+)?$/.test(s)) s = s.slice(1);
  const neg = s.startsWith('-');
  const [i = '', f] = (neg ? s.slice(1) : s).split('.');
  return `${neg ? '−' : ''}${i.replace(/\B(?=(\d{3})+(?!\d))/g, '.')}${f ? `,${f}` : ''}`;
}

export const kg = (n: number, d = 1) => `${dec(n, d)} KG`;

export const signed = (n: number, d = 1) => `${n > 0 ? '+' : n < 0 ? '−' : '±'}${dec(Math.abs(n), d)}`;

/** Entero con punto de miles: 2695 → "2.695". */
export const int = (n: number) => dec(Math.round(n), 0);

/** Horas decimales → «H:MM», redondeando los minutos antes de partir (7,999 → «8:00», no «7:60»). */
export function hm(h: number): string {
  const m = Math.round(h * 60);
  return `${Math.floor(m / 60)}:${String(m % 60).padStart(2, '0')}`;
}

/** Porcentaje entero con espacio fijo antes del signo (norma en español): 58 → «58 %». */
export const pct = (n: number) => `${int(n)}\u00a0%`;

/** Hasta d decimales, sin ceros de relleno: num(21.5) → «21,5» · num(20) → «20» · num(1500.25, 2) → «1.500,25». */
export function num(n: number, d = 1): string {
  const s = dec(n, d);
  return s.includes(',') ? s.replace(/,?0+$/, '') : s;
}
