import { fitRoute, fitSeries, type Box, type XY } from './project';

/** Tamaño del bloque de la tarjeta (4:5, post). La historia 9:16 lo centra en un lienzo más alto. */
export const CARD_W = 1080;
export const CARD_H = 1350;

import type { CardFormat } from './format';
import { dec, pct } from '@/core/format/number';
export { CARD_FORMATS, isCardFormat, type CardFormat } from './format';
/** Margen superior de la historia: múltiplo de la grilla (60) y fuera de la zona que tapa la app (~250 px). */
export const STORY_TOP = 300;
export const cardSize = (f: CardFormat) => ({ w: CARD_W, h: f === 'story' ? 1920 : CARD_H });

const C = {
  void: '#000000',
  panel: '#111111',
  line: '#222222',
  alert: '#ff2a2a',
  ok: '#00ff66',
  active: '#ffb800',
  ink: '#e8e8e8',
  dim: '#8a8a8a',
  mute: '#4a4a4a',
};
/** Lo que el tema cambia en la tarjeta: marca (logo) y tinte de paneles/bordes. Rojo/verde/ámbar no. */
export interface CardLook {
  brand: string;
  panel: string;
  line: string;
}
export const DEFAULT_LOOK: CardLook = { brand: C.active, panel: C.panel, line: C.line };

const FONT = '"JetBrains Mono Variable", ui-monospace, monospace';

export interface ProgressCardData {
  date: string;
  startKg: number;
  currentKg: number;
  targetKg: number;
  days: number;
  pct: number; // 0..1
  streak: number;
  km: number;
  rank: string;
  real: { x: number; y: number }[]; // x = día de misión, y = kg
  ideal: { x: number; y: number }[];
  xMax: number;
  /** lema propio (reemplaza «SIN EXCUSAS.») */
  motto?: string;
  /** Fecha estimada al ritmo de 7 días (opcional). */
  eta?: { text: string; tone: 'ok' | 'active' | 'alert' } | null;
  version: string;
}

export interface RunCardData {
  date: string;
  km: number;
  duration: string;
  pace: string;
  kcal: number;
  route: { lat: number; lon: number }[];
  records: string[];
  motto?: string;
  version: string;
}

export interface DayCardData {
  date: string;
  /** «DÍA 12 · CERRADO» */
  title: string;
  status: 'ok' | 'fail' | 'open' | 'risk' | 'void';
  headline: string;
  lines: { label: string; value: string; tone: 'ok' | 'alert' | 'active' | 'dim' }[];
  score: { done: number; total: number };
  streak: number;
  motto?: string;
  version: string;
}

type Ctx = CanvasRenderingContext2D;

function text(ctx: Ctx, s: string, x: number, y: number, size: number, color: string, o: { weight?: number; align?: CanvasTextAlign; spacing?: number } = {}) {
  ctx.font = `${o.weight ?? 400} ${size}px ${FONT}`;
  ctx.fillStyle = color;
  ctx.textAlign = o.align ?? 'left';
  ctx.textBaseline = 'alphabetic';
  if ('letterSpacing' in ctx) (ctx as Ctx & { letterSpacing: string }).letterSpacing = `${o.spacing ?? 0}px`;
  ctx.fillText(s, x, y);
}

function brackets(ctx: Ctx, b: Box, color: string, len = 36, w = 5) {
  ctx.strokeStyle = color;
  ctx.lineWidth = w;
  ctx.lineCap = 'butt';
  const { x, y, w: bw, h } = b;
  const seg = (pts: [number, number][]) => {
    ctx.beginPath();
    pts.forEach(([px, py], i) => (i ? ctx.lineTo(px, py) : ctx.moveTo(px, py)));
    ctx.stroke();
  };
  seg([[x, y + len], [x, y], [x + len, y]]);
  seg([[x + bw - len, y], [x + bw, y], [x + bw, y + len]]);
  seg([[x, y + h - len], [x, y + h], [x + len, y + h]]);
  seg([[x + bw - len, y + h], [x + bw, y + h], [x + bw, y + h - len]]);
}

function polyline(ctx: Ctx, pts: readonly XY[], color: string, width: number, dash: number[] = []) {
  if (pts.length < 2) return;
  ctx.strokeStyle = color;
  ctx.lineWidth = width;
  ctx.lineJoin = 'round';
  ctx.lineCap = 'round';
  ctx.setLineDash(dash);
  ctx.beginPath();
  pts.forEach((p, i) => (i ? ctx.lineTo(p.x, p.y) : ctx.moveTo(p.x, p.y)));
  ctx.stroke();
  ctx.setLineDash([]);
}

/** Fondo negro con grilla táctica tenue en todo el lienzo (la historia la continúa arriba y abajo). */
function background(ctx: Ctx, w: number, h: number) {
  ctx.fillStyle = C.void;
  ctx.fillRect(0, 0, w, h);
  ctx.strokeStyle = '#0c0c0c';
  ctx.lineWidth = 1;
  for (let x = 0; x <= w; x += 60) {
    ctx.beginPath();
    ctx.moveTo(x + 0.5, 0);
    ctx.lineTo(x + 0.5, h);
    ctx.stroke();
  }
  for (let y = 0; y <= h; y += 60) {
    ctx.beginPath();
    ctx.moveTo(0, y + 0.5);
    ctx.lineTo(w, y + 0.5);
    ctx.stroke();
  }
}

/** Marco: esquinas en el color del resultado, logo en la marca del tema, lema y versión. */
function frame(ctx: Ctx, accent: string, look: CardLook, date: string, version: string, motto = 'SIN EXCUSAS.') {
  brackets(ctx, { x: 40, y: 40, w: CARD_W - 80, h: CARD_H - 80 }, accent);
  ctx.fillStyle = look.brand;
  ctx.fillRect(90, 100, 16, 16);
  text(ctx, 'DEFICIT//OS', 124, 116, 30, C.ink, { weight: 700, spacing: 8 });
  text(ctx, date, CARD_W - 90, 116, 28, C.dim, { align: 'right', spacing: 4 });
  ctx.fillStyle = look.line;
  ctx.fillRect(90, 150, CARD_W - 180, 2);
  text(ctx, motto, 90, CARD_H - 96, 30, C.ink, { weight: 800, spacing: 10 });
  text(ctx, `v${version}`, CARD_W - 90, CARD_H - 96, 24, C.mute, { align: 'right', spacing: 4 });
}

function stat(ctx: Ctx, label: string, value: string, x: number, y: number, color = C.ink, align: CanvasTextAlign = 'left') {
  text(ctx, label, x, y, 24, C.dim, { spacing: 6, align });
  text(ctx, value, x, y + 66, 60, color, { weight: 700, align });
}

export function drawProgressCard(ctx: Ctx, d: ProgressCardData, look: CardLook = DEFAULT_LOOK) {
  const lost = d.startKg - d.currentKg;
  const good = lost > 0;
  frame(ctx, good ? C.ok : C.alert, look, d.date, d.version, d.motto);

  text(ctx, good ? 'KG PERDIDOS' : 'KG GANADOS', 90, 236, 28, C.dim, { spacing: 8 });
  text(ctx, `${good ? '−' : '+'}${dec(Math.abs(lost))}`, 82, 420, 210, good ? C.ok : C.alert, { weight: 800 });
  text(ctx, `EN ${d.days} DÍA${d.days === 1 ? '' : 'S'} DE MISIÓN`, 90, 480, 28, C.ink, { spacing: 6 });

  const y0 = 560;
  stat(ctx, 'ACTUAL', dec(d.currentKg), 90, y0);
  stat(ctx, 'META', dec(d.targetKg), CARD_W / 2, y0, C.ink, 'center');
  stat(ctx, 'FALTAN', dec(Math.max(0, d.currentKg - d.targetKg)), CARD_W - 90, y0, C.alert, 'right');

  // barra de progreso
  const by = 690;
  ctx.fillStyle = look.line;
  ctx.fillRect(90, by, CARD_W - 180, 22);
  ctx.fillStyle = d.pct >= 1 ? C.ok : C.active;
  ctx.fillRect(90, by, (CARD_W - 180) * Math.min(1, Math.max(0, d.pct)), 22);
  text(ctx, `${pct(Math.min(1, Math.max(0, d.pct)) * 100)} COMPLETADO`, 90, by + 64, 26, C.dim, { spacing: 6 });

  // mini gráfico: proyección ideal punteada vs real sólido
  const box: Box = { x: 90, y: 800, w: CARD_W - 180, h: 180 };
  ctx.fillStyle = look.panel;
  ctx.fillRect(box.x - 20, box.y - 20, box.w + 40, box.h + 40);
  const all = [...d.real.map((p) => p.y), ...d.ideal.map((p) => p.y), d.targetKg];
  const lo = Math.min(...all) - 0.5;
  const hi = Math.max(...all) + 0.5;
  const ty = fitSeries([{ x: 0, y: d.targetKg }], box, lo, hi, 0, d.xMax)[0]!.y;
  ctx.fillStyle = C.ok;
  ctx.globalAlpha = 0.6;
  ctx.fillRect(box.x, ty, box.w, 2);
  ctx.globalAlpha = 1;
  polyline(ctx, fitSeries(d.ideal, box, lo, hi, 0, d.xMax), C.dim, 4, [16, 12]);
  const real = fitSeries(d.real, box, lo, hi, 0, d.xMax);
  polyline(ctx, real, C.active, 6);
  const last = real[real.length - 1];
  if (last) {
    ctx.fillStyle = C.active;
    ctx.beginPath();
    ctx.arc(last.x, last.y, 10, 0, Math.PI * 2);
    ctx.fill();
  }
  const ly = box.y + box.h + 62;
  text(ctx, '— REAL', box.x, ly, 22, C.active, { spacing: 4 });
  text(ctx, '- - IDEAL', box.x + 170, ly, 22, C.dim, { spacing: 4 });
  text(ctx, '— META', box.x + 380, ly, 22, C.ok, { spacing: 4 });
  if (d.eta) text(ctx, d.eta.text, box.x + box.w, ly, 22, C[d.eta.tone], { weight: 700, align: 'right', spacing: 4 });

  const y1 = 1110;
  stat(ctx, 'RACHA', `${d.streak}d`, 90, y1, d.streak > 0 ? C.ok : C.ink);
  stat(ctx, 'KM', dec(d.km, 0), CARD_W / 2, y1, C.ink, 'center');
  stat(ctx, 'RANGO', d.rank.toUpperCase(), CARD_W - 90, y1, C.active, 'right');
}

export function drawRunCard(ctx: Ctx, d: RunCardData, look: CardLook = DEFAULT_LOOK) {
  frame(ctx, C.active, look, d.date, d.version, d.motto);
  text(ctx, 'DISTANCIA', 90, 236, 28, C.dim, { spacing: 8 });
  text(ctx, dec(d.km, 2), 82, 420, 210, C.active, { weight: 800 });
  const kmW = ctx.measureText(dec(d.km, 2)).width;
  text(ctx, 'KM', 82 + kmW + 16, 420, 60, C.dim, { weight: 700 });

  const box: Box = { x: 90, y: 480, w: CARD_W - 180, h: 520 };
  ctx.fillStyle = look.panel;
  ctx.fillRect(box.x, box.y, box.w, box.h);
  const pts = fitRoute(d.route, box, 40);
  if (pts.length > 1) {
    polyline(ctx, pts, C.void, 16);
    polyline(ctx, pts, C.ok, 7);
    const a = pts[0]!;
    const b = pts[pts.length - 1]!;
    ctx.fillStyle = C.ink;
    ctx.fillRect(a.x - 9, a.y - 9, 18, 18);
    ctx.fillStyle = C.alert;
    ctx.beginPath();
    ctx.arc(b.x, b.y, 12, 0, Math.PI * 2);
    ctx.fill();
  } else {
    text(ctx, 'SIN RUTA GPS', CARD_W / 2, box.y + box.h / 2, 30, C.mute, { align: 'center', spacing: 8 });
  }

  const y1 = 1080;
  stat(ctx, 'TIEMPO', d.duration, 90, y1);
  stat(ctx, 'RITMO /KM', d.pace, CARD_W / 2, y1, C.ink, 'center');
  stat(ctx, 'KCAL', String(d.kcal), CARD_W - 90, y1, C.ok, 'right');
  if (d.records.length) text(ctx, `★ RÉCORD: ${d.records.join(' · ').toUpperCase()}`, 90, 1200, 24, C.ok, { weight: 700, spacing: 4 });
}

const DAY_WORD: Record<DayCardData['status'], string> = { ok: 'CUMPLIDO', fail: 'PERDIDO', open: 'EN CURSO', risk: 'ZONA ROJA', void: 'SIN DATOS' };
const DAY_COLOR: Record<DayCardData['status'], string> = { ok: C.ok, fail: C.alert, open: C.active, risk: C.alert, void: C.dim };

/** Corta un texto en renglones que entren en `maxW` (como mucho `max`; el último lleva «…» si sobra). */
export function wrapLines(ctx: Ctx, s: string, maxW: number, max: number): string[] {
  const words = s.split(/\s+/).filter(Boolean);
  const out: string[] = [];
  let cur = '';
  for (const w of words) {
    const next = cur ? `${cur} ${w}` : w;
    if (ctx.measureText(next).width <= maxW || !cur) cur = next;
    else {
      out.push(cur);
      cur = w;
    }
  }
  if (cur) out.push(cur);
  if (out.length <= max) return out;
  const kept = out.slice(0, max);
  let last = kept[max - 1]!;
  while (last.length > 1 && ctx.measureText(`${last}…`).width > maxW) last = last.slice(0, -1);
  kept[max - 1] = `${last.trimEnd()}…`;
  return kept;
}

export function drawDayCard(ctx: Ctx, d: DayCardData, look: CardLook = DEFAULT_LOOK) {
  const color = DAY_COLOR[d.status];
  frame(ctx, color, look, d.date, d.version, d.motto);
  text(ctx, 'REPORTE DE CAMPO', 90, 236, 28, C.dim, { spacing: 8 });
  text(ctx, DAY_WORD[d.status], 84, 356, 116, color, { weight: 800, spacing: 2 });
  text(ctx, d.title.toUpperCase(), 90, 414, 28, C.ink, { spacing: 6 });

  ctx.font = `400 30px ${FONT}`;
  if ('letterSpacing' in ctx) (ctx as Ctx & { letterSpacing: string }).letterSpacing = '1px';
  wrapLines(ctx, d.headline, CARD_W - 180, 3).forEach((l, i) => text(ctx, l, 90, 480 + i * 42, 30, C.ink, { spacing: 1 }));

  const top = 630;
  const rowH = Math.min(64, Math.floor(480 / Math.max(1, d.lines.length)));
  ctx.fillStyle = look.panel;
  ctx.fillRect(70, top - 20, CARD_W - 140, rowH * d.lines.length + 24);
  d.lines.slice(0, 8).forEach((l, i) => {
    const y = top + i * rowH + rowH * 0.66;
    text(ctx, l.label.toUpperCase(), 100, y, 26, C.dim, { spacing: 4 });
    text(ctx, l.value, CARD_W - 100, y, 34, C[l.tone], { weight: 700, align: 'right' });
    if (i < d.lines.length - 1) {
      ctx.fillStyle = look.line;
      ctx.fillRect(100, top + (i + 1) * rowH, CARD_W - 200, 2);
    }
  });

  const y1 = top + rowH * d.lines.length + 74;
  const full = d.score.done === d.score.total;
  text(ctx, `OBJETIVOS ${d.score.done}/${d.score.total}`, 90, y1, 30, full ? C.ok : d.score.done >= 3 ? C.active : C.alert, { weight: 700, spacing: 6 });
  text(ctx, `RACHA ${d.streak}D`, CARD_W - 90, y1, 30, d.streak > 0 ? C.ok : C.dim, { weight: 700, spacing: 6, align: 'right' });
}

export type CardSpec = { kind: 'progress'; data: ProgressCardData } | { kind: 'run'; data: RunCardData } | { kind: 'day'; data: DayCardData };

export interface CardOpts {
  format?: CardFormat;
  look?: CardLook;
}

/** Dibuja la tarjeta completa en un contexto del tamaño de `cardSize(format)`. */
export function drawCard(ctx: Ctx, spec: CardSpec, { format = 'post', look = DEFAULT_LOOK }: CardOpts = {}) {
  const { w, h } = cardSize(format);
  background(ctx, w, h);
  ctx.save();
  if (format === 'story') ctx.translate(0, STORY_TOP);
  if (spec.kind === 'progress') drawProgressCard(ctx, spec.data, look);
  else if (spec.kind === 'day') drawDayCard(ctx, spec.data, look);
  else drawRunCard(ctx, spec.data, look);
  ctx.restore();
}

/** Renderiza la tarjeta a PNG. Espera las fuentes para no caer en la tipografía por defecto. */
export async function renderCard(spec: CardSpec, opts: CardOpts = {}): Promise<Blob> {
  if (document.fonts) await Promise.all([400, 700, 800].map((w) => document.fonts.load(`${w} 40px ${FONT}`).catch(() => []))).catch(() => undefined);
  const { w, h } = cardSize(opts.format ?? 'post');
  const canvas = document.createElement('canvas');
  canvas.width = w;
  canvas.height = h;
  const ctx = canvas.getContext('2d');
  if (!ctx) throw new Error('Canvas no disponible');
  drawCard(ctx, spec, opts);
  return new Promise((ok, ko) => canvas.toBlob((b) => (b ? ok(b) : ko(new Error('No se pudo generar la imagen'))), 'image/png'));
}

/** Comparte con la hoja nativa si el sistema acepta archivos; si no, descarga. */
export async function shareOrDownload(blob: Blob, filename: string, title: string): Promise<'shared' | 'downloaded' | 'cancelled'> {
  const file = new File([blob], filename, { type: 'image/png' });
  const nav = navigator as Navigator & { canShare?: (d: ShareData) => boolean };
  if (nav.share && nav.canShare?.({ files: [file] })) {
    try {
      await nav.share({ files: [file], title });
      return 'shared';
    } catch (e) {
      if (e instanceof DOMException && e.name === 'AbortError') return 'cancelled';
    }
  }
  downloadBlob(blob, filename);
  return 'downloaded';
}

export function downloadBlob(blob: Blob, filename: string) {
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 10_000);
}
