// Fotos reales al tope de cada clase (C2 0.0.97). Corre dentro de la página: `page.evaluate(makePhotos, spec)`.
/** Foto real con ruido, codificada como la app (WebP), con la calidad más alta que entra en `maxBytes`. */
function makePhotos(spec) {
  // como `fitToBudget` de la app: baja la calidad hasta 0,45 y después achica ×0,8
  const enc = (w, h, maxBytes, salt) => {
    for (let k = 1; ; k *= 0.8) {
      const u = draw(Math.round(w * k), Math.round(h * k), salt, maxBytes);
      if (u) return u;
    }
  };
  const draw = (w, h, salt, maxBytes) => {
    const c = document.createElement('canvas');
    c.width = w;
    c.height = h;
    const g = c.getContext('2d');
    const grd = g.createLinearGradient(0, 0, w, h);
    grd.addColorStop(0, `hsl(${salt * 37},40%,30%)`);
    grd.addColorStop(1, `hsl(${salt * 91},50%,60%)`);
    g.fillStyle = grd;
    g.fillRect(0, 0, w, h);
    const img = g.getImageData(0, 0, w, h);
    let s = salt * 7919 + 1;
    for (let i = 0; i < img.data.length; i += 4) {
      s = (s * 16807) % 2147483647;
      const n = (s % 90) - 45;
      img.data[i] += n;
      img.data[i + 1] += n;
      img.data[i + 2] += n;
    }
    g.putImageData(img, 0, 0);
    for (let q = 0.9; q >= 0.44; q -= 0.05) {
      const u = c.toDataURL('image/webp', q);
      if (Math.floor(((u.length - u.indexOf(',') - 1) * 3) / 4) <= maxBytes) return u;
    }
    return null;
  };
  const day = (n) => {
    const d = new Date(Date.now() - n * 864e5);
    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
  };
  const gallery = [];
  for (let i = 0; i < spec.gallery; i++) {
    const n = Math.round((spec.days * (spec.gallery - 1 - i)) / Math.max(1, spec.gallery - 1));
    gallery.push({ id: `g${i}`, date: day(n), ts: Date.now() - n * 864e5, dataUrl: enc(270, 360, 22 * 1024, i + 1) });
  }
  const photos = {
    avatar: enc(256, 256, 24 * 1024, 101),
    banner: enc(960, 540, 48 * 1024, 102),
    day1: { date: day(spec.days), dataUrl: enc(540, 720, 120 * 1024, 103) },
    current: { date: day(0), dataUrl: enc(540, 720, 120 * 1024, 104) },
  };
  localStorage.setItem('dos:gallery', JSON.stringify({ v: 1, data: gallery }));
  localStorage.setItem('dos:photos', JSON.stringify({ v: 1, data: photos }));
  return { gallery: gallery.map((g) => g.dataUrl.length), photos: Object.fromEntries(Object.entries(photos).map(([k, v]) => [k, (v.dataUrl ?? v).length])) };
}

module.exports = { makePhotos };
