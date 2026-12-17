export interface CompressOptions {
  /** Lado mayor máximo en px (o lado del cuadrado si `square`). */
  max: number;
  quality: number; // 0..1 (calidad inicial)
  square?: boolean; // recorte centrado 1:1
  /** Tope de bytes: si se pasa, baja calidad (hasta 0.45) y después tamaño (×0.8, hasta 3 veces). */
  maxBytes?: number;
}

/** Bytes aproximados de un data URL base64. */
export const dataUrlBytes = (u: string) => Math.round(((u.length - u.indexOf(',') - 1) * 3) / 4);

const MIN_Q = 0.45;

/**
 * Busca la primera codificación que entra en el tope: primero calidad (de a 0.1), después escala.
 * `encodeAt(q, scale)` devuelve un data URL. Si nada entra, devuelve la más chica que probó.
 */
export function fitToBudget(encodeAt: (q: number, scale: number) => string, quality: number, maxBytes?: number): string {
  let best = encodeAt(quality, 1);
  if (!maxBytes || dataUrlBytes(best) <= maxBytes) return best;
  for (let scale = 1, round = 0; round < 4; round++, scale *= 0.8) {
    for (let q = round === 0 ? quality - 0.1 : MIN_Q; q >= MIN_Q - 1e-9; q -= 0.1) {
      const u = encodeAt(Math.round(q * 100) / 100, Math.round(scale * 1000) / 1000);
      if (dataUrlBytes(u) < dataUrlBytes(best)) best = u;
      if (dataUrlBytes(u) <= maxBytes) return u;
    }
  }
  return best;
}

/** Decodifica respetando la orientación EXIF (fotos de celular). */
async function decode(file: Blob): Promise<ImageBitmap | HTMLImageElement> {
  if ('createImageBitmap' in window) {
    try {
      return await createImageBitmap(file, { imageOrientation: 'from-image' });
    } catch {
      /* fallback abajo */
    }
  }
  const url = URL.createObjectURL(file);
  try {
    const img = new Image();
    img.src = url;
    await img.decode();
    return img;
  } finally {
    URL.revokeObjectURL(url);
  }
}

/**
 * WebP cuando el navegador sabe codificarlo (Chrome/Android: ~mitad de bytes que JPEG a igual calidad);
 * Safari devuelve PNG ante `image/webp`, así que ahí va JPEG.
 */
function encode(canvas: HTMLCanvasElement, q: number): string {
  const webp = canvas.toDataURL('image/webp', q);
  return webp.startsWith('data:image/webp') ? webp : canvas.toDataURL('image/jpeg', q);
}

/** Redimensiona y comprime a data URL (para guardar en localStorage), respetando un tope de bytes. */
export async function compressImage(file: Blob, opts: CompressOptions): Promise<string> {
  const src = await decode(file);
  const sw = src.width;
  const sh = src.height;
  let sx = 0;
  let sy = 0;
  let cw = sw;
  let ch = sh;
  if (opts.square) {
    const side = Math.min(sw, sh);
    sx = (sw - side) / 2;
    sy = (sh - side) / 2;
    cw = ch = side;
  }
  const base = Math.min(1, opts.max / Math.max(cw, ch));
  const canvas = document.createElement('canvas');
  const ctx = canvas.getContext('2d');
  if (!ctx) throw new Error('Canvas no disponible');
  let drawn = -1;
  const draw = (scale: number) => {
    if (scale === drawn) return;
    const w = Math.max(1, Math.round(cw * base * scale));
    const h = Math.max(1, Math.round(ch * base * scale));
    canvas.width = w;
    canvas.height = h;
    ctx.fillStyle = '#000';
    ctx.fillRect(0, 0, w, h);
    ctx.imageSmoothingQuality = 'high';
    ctx.drawImage(src, sx, sy, cw, ch, 0, 0, w, h);
    drawn = scale;
  };
  try {
    const out = fitToBudget((q, scale) => (draw(scale), encode(canvas, q)), opts.quality, opts.maxBytes);
    // un canvas que no se pudo dibujar devuelve «data:,»: mejor fallar que guardar una foto vacía
    if (!out.startsWith('data:image/') || dataUrlBytes(out) < 64) throw new Error('Codificación vacía');
    return out;
  } finally {
    if ('close' in src) src.close();
  }
}
