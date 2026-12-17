export interface CompressOptions {
  /** Lado mayor máximo en px (o lado del cuadrado si `square`). */
  max: number;
  quality: number; // 0..1 JPEG
  square?: boolean; // recorte centrado 1:1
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

/** Redimensiona y comprime a JPEG data URL (para guardar en localStorage). */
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
  const scale = Math.min(1, opts.max / Math.max(cw, ch));
  const w = Math.max(1, Math.round(cw * scale));
  const h = Math.max(1, Math.round(ch * scale));
  const canvas = document.createElement('canvas');
  canvas.width = w;
  canvas.height = h;
  const ctx = canvas.getContext('2d');
  if (!ctx) throw new Error('Canvas no disponible');
  ctx.fillStyle = '#000';
  ctx.fillRect(0, 0, w, h);
  ctx.imageSmoothingQuality = 'high';
  ctx.drawImage(src, sx, sy, cw, ch, 0, 0, w, h);
  if ('close' in src) src.close();
  return canvas.toDataURL('image/jpeg', opts.quality);
}

/** Bytes aproximados de un data URL base64. */
export const dataUrlBytes = (u: string) => Math.round(((u.length - u.indexOf(',') - 1) * 3) / 4);
