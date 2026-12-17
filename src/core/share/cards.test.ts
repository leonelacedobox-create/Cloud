import { describe, expect, it } from 'vitest';
import { THEMES } from '@/core/theme/themes';
import { CARD_H, cardSize, drawCard, isCardFormat, STORY_TOP, wrapLines, type CardSpec } from './cards';

/** Contexto 2D falso: registra rellenos (color + rect) y traslados; el resto no hace nada. */
function fakeCtx() {
  const fills: { color: string; x: number; y: number; w: number; h: number }[] = [];
  const translates: [number, number][] = [];
  const state: Record<string, unknown> = { fillStyle: '#000' };
  const ctx = new Proxy(state, {
    get(t, k: string) {
      if (k in t) return t[k];
      if (k === 'fillRect') return (x: number, y: number, w: number, h: number) => fills.push({ color: String(t.fillStyle), x, y, w, h });
      if (k === 'translate') return (x: number, y: number) => translates.push([x, y]);
      if (k === 'measureText') return (s: string) => ({ width: s.length * 10 });
      return () => undefined;
    },
    set(t, k: string, v) {
      t[k] = v;
      return true;
    },
  }) as unknown as CanvasRenderingContext2D;
  return { ctx, fills, translates };
}

const run: CardSpec = {
  kind: 'run',
  data: { date: '17/12/2026', km: 5.02, duration: '27:10', pace: '5:25', kcal: 410, route: [], records: [], version: '0.0.80' },
};
const progress: CardSpec = {
  kind: 'progress',
  data: {
    date: '17/12/2026', startKg: 96, currentKg: 89, targetKg: 84, days: 120, pct: 0.58, streak: 6, km: 210, rank: 'Sargento',
    real: [{ x: 0, y: 96 }, { x: 120, y: 89 }], ideal: [{ x: 0, y: 96 }, { x: 180, y: 84 }], xMax: 180, version: '0.0.80',
  },
};

describe('tarjetas compartibles', () => {
  it('formatos: post 4:5 y historia 9:16', () => {
    expect(cardSize('post')).toEqual({ w: 1080, h: 1350 });
    expect(cardSize('story')).toEqual({ w: 1080, h: 1920 });
    expect(isCardFormat('story')).toBe(true);
    expect(isCardFormat('reel')).toBe(false);
  });

  it('la historia centra el bloque sin cortar la grilla y deja aire para la interfaz de la red', () => {
    expect(STORY_TOP % 60).toBe(0);
    expect(STORY_TOP).toBeGreaterThanOrEqual(250);
    expect(1920 - CARD_H - STORY_TOP).toBeGreaterThanOrEqual(250);
    const { ctx, fills, translates } = fakeCtx();
    drawCard(ctx, run, { format: 'story' });
    expect(fills[0]).toMatchObject({ x: 0, y: 0, w: 1080, h: 1920 });
    expect(translates).toEqual([[0, STORY_TOP]]);
  });

  it('el post no se traslada', () => {
    const { ctx, fills, translates } = fakeCtx();
    drawCard(ctx, run);
    expect(fills[0]).toMatchObject({ w: 1080, h: 1350 });
    expect(translates).toEqual([]);
  });

  it('el tema cambia logo y paneles; los colores con significado no', () => {
    const sangre = THEMES.find((t) => t.id === 'sangre')!;
    for (const spec of [run, progress]) {
      const { ctx, fills } = fakeCtx();
      drawCard(ctx, spec, { look: sangre });
      const colors = fills.map((f) => f.color);
      expect(fills.find((f) => f.w === 16 && f.h === 16)?.color).toBe(sangre.brand);
      expect(colors).toContain(sangre.panel);
      expect(colors).not.toContain('#111111');
    }
    const { ctx, fills } = fakeCtx();
    drawCard(ctx, progress, { look: sangre });
    // barra de progreso: ámbar (métrica activa) en cualquier tema
    expect(fills.some((f) => f.color === '#ffb800' && f.y === 690)).toBe(true);
  });

  it('reporte de campo: entra en el bloque, con el panel del tema y las líneas separadas', () => {
    const day: CardSpec = {
      kind: 'day',
      data: {
        date: '17/12/2026', title: 'Día 12 · cerrado', status: 'fail', headline: 'Día perdido: no entrenaste. Deuda: +3,0 km.',
        lines: Array.from({ length: 8 }, (_, i) => ({ label: `L${i}`, value: `${i}`, tone: 'ok' as const })),
        score: { done: 3, total: 5 }, streak: 0, version: '0.0.80',
      },
    };
    const sangre = THEMES.find((t) => t.id === 'sangre')!;
    const { ctx, fills } = fakeCtx();
    drawCard(ctx, day, { look: sangre });
    const panel = fills.find((f) => f.color === sangre.panel)!;
    expect(panel.y + panel.h).toBeLessThan(CARD_H - 160);
    expect(fills.filter((f) => f.color === sangre.line && f.h === 2 && f.x === 100)).toHaveLength(7);
  });

  it('corta el titular en renglones y marca lo que sobra', () => {
    const { ctx } = fakeCtx();
    // medidas falsas: 10 px por carácter
    expect(wrapLines(ctx, 'uno dos tres cuatro', 80, 3)).toEqual(['uno dos', 'tres', 'cuatro']);
    expect(wrapLines(ctx, 'uno dos tres cuatro cinco seis', 80, 2)).toEqual(['uno dos', 'tres…']);
  });
});
