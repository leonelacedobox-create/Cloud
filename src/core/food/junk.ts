/** Palabras que delatan chatarra en el nombre de una comida (sin tildes, minúsculas). */
export const JUNK_WORDS = [
  'pizza', 'hamburguesa', 'burger', 'papas fritas', 'fritas', 'helado', 'alfajor', 'gaseosa', 'coca', 'sprite', 'fanta', 'pepsi',
  'cerveza', 'birra', 'fernet', 'chocolate', 'torta', 'factura', 'medialuna', 'golosina', 'caramelo', 'galletita', 'nachos',
  'chizito', 'snack', 'pancho', 'superpancho', 'dona', 'donut', 'mcdonald', 'mc donald', 'burger king', 'kfc', 'chipa frita',
  'churro', 'bizcocho', 'oreo', 'chocotorta', 'milkshake', 'frappe', 'dulce de leche',
] as const;

const norm = (s: string) => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();

/** ¿El nombre suena a chatarra? */
export const looksJunk = (label: string | undefined) => {
  if (!label) return false;
  const t = norm(label);
  return JUNK_WORDS.some((w) => t.includes(w));
};

/** Chatarra: la marca explícita manda; sin marca, se deduce del nombre. */
export const isJunk = (e: { label?: string; junk?: boolean }) => (typeof e.junk === 'boolean' ? e.junk : looksJunk(e.label));
