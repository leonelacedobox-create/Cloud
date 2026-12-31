const MAX_SIDE = 1000;

export function loadImage(src: string, crossOrigin = false): Promise<HTMLImageElement> {
  return new Promise((resolve, reject) => {
    const image = new Image();
    if (crossOrigin) image.crossOrigin = 'anonymous';
    image.onload = () => resolve(image);
    image.onerror = () => reject(new Error('No se pudo leer la imagen.'));
    image.src = src;
  });
}

/** Reduce una foto a un tamaño razonable y la devuelve como data URL (JPEG). */
export async function compressImage(blob: Blob): Promise<string> {
  const objectUrl = URL.createObjectURL(blob);
  try {
    const image = await loadImage(objectUrl);
    // Un SVG sin dimensiones declaradas informa de tamaño 0.
    const width = image.naturalWidth || MAX_SIDE;
    const height = image.naturalHeight || MAX_SIDE;
    const scale = Math.min(1, MAX_SIDE / Math.max(width, height));
    const canvas = document.createElement('canvas');
    canvas.width = Math.round(width * scale);
    canvas.height = Math.round(height * scale);
    const context = canvas.getContext('2d');
    if (!context) throw new Error('No se pudo procesar la imagen.');
    // JPEG no tiene transparencia: sin fondo, un PNG transparente saldría negro.
    context.fillStyle = '#ffffff';
    context.fillRect(0, 0, canvas.width, canvas.height);
    context.drawImage(image, 0, 0, canvas.width, canvas.height);
    return canvas.toDataURL('image/jpeg', 0.82);
  } finally {
    URL.revokeObjectURL(objectUrl);
  }
}

function parseUrl(text: string): URL | null {
  try {
    return new URL(text);
  } catch {
    return null;
  }
}

export interface ImportedImage {
  imageUrl: string;
  /** false: el sitio no permite descargarla y solo se verá con conexión. */
  savedOffline: boolean;
}

/** Descarga la imagen de una URL. Si el sitio lo impide (CORS), conserva el enlace. */
export async function importImageFromUrl(input: string): Promise<ImportedImage> {
  const url = parseUrl(input.trim());
  if (!url || !/^https?:$/.test(url.protocol)) {
    throw new Error('Escribe un enlace completo que empiece por https://');
  }
  try {
    const response = await fetch(url, { credentials: 'omit' });
    if (response.ok) {
      return { imageUrl: await compressImage(await response.blob()), savedOffline: true };
    }
  } catch {
    // Bloqueada por CORS o no es una imagen: se prueba como enlace directo.
  }
  try {
    await loadImage(url.href);
  } catch {
    throw new Error('Ese enlace no abre una imagen. Comprueba que sea la dirección directa.');
  }
  return { imageUrl: url.href, savedOffline: false };
}
