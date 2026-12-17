import { describe, expect, it } from 'vitest';
import { DEFAULT_LAYOUT, DEFAULT_ORDER, isDefaultLayout, moveModule, parseHudLayout, toggleModule, visibleModules } from './layout';

describe('disposición del HUD', () => {
  it('sin datos: orden por defecto, nada oculto', () => {
    expect(parseHudLayout(undefined)).toEqual(DEFAULT_LAYOUT);
    expect(parseHudLayout('basura')).toEqual(DEFAULT_LAYOUT);
    expect(isDefaultLayout(parseHudLayout(null))).toBe(true);
  });

  it('descarta desconocidos y repetidos y completa los que faltan junto a su vecino', () => {
    const l = parseHudLayout({ order: ['chart', 'chart', 'nope', 'deviation', 'operator'], hidden: [] });
    expect(l.order).toHaveLength(DEFAULT_ORDER.length);
    expect(new Set(l.order).size).toBe(DEFAULT_ORDER.length);
    // chart primero (elegido); pesaje y los demás faltantes van tras su vecino anterior del orden por defecto
    expect(l.order[0]).toBe('chart');
    expect(l.order[1]).toBe('deviation');
    expect(l.order.indexOf('weighin')).toBe(l.order.indexOf('deviation') + 1);
    expect(l.order.indexOf('report')).toBe(l.order.indexOf('weighin') + 1);
    expect(l.order.indexOf('plan')).toBe(l.order.indexOf('report') + 1);
    expect(l.order.indexOf('intensity')).toBe(l.order.indexOf('plan') + 1);
    expect(l.order.indexOf('predictor')).toBe(l.order.indexOf('intensity') + 1);
    expect(l.order.at(-1)).toBe('operator');
  });

  it('un módulo nuevo aparece tras su vecino del orden por defecto, no al final', () => {
    const saved = DEFAULT_ORDER.filter((id) => id !== 'hydration');
    const l = parseHudLayout({ order: saved });
    expect(l.order.indexOf('hydration')).toBe(l.order.indexOf('budget') + 1);
  });

  it('desvío y deuda no se pueden ocultar', () => {
    expect(parseHudLayout({ hidden: ['debt', 'deviation', 'heatmap'] }).hidden).toEqual(['heatmap']);
    expect(toggleModule(DEFAULT_LAYOUT, 'debt')).toBe(DEFAULT_LAYOUT);
    const h = toggleModule(DEFAULT_LAYOUT, 'scenario');
    expect(h.hidden).toEqual(['scenario']);
    expect(visibleModules(h)).not.toContain('scenario');
    expect(toggleModule(h, 'scenario').hidden).toEqual([]);
  });

  it('mover sube/baja una posición y respeta los bordes', () => {
    const up = moveModule(DEFAULT_LAYOUT, 'weighin', -1);
    expect(up.order.slice(0, 2)).toEqual(['weighin', 'deviation']);
    expect(moveModule(up, 'weighin', -1)).toBe(up);
    expect(moveModule(DEFAULT_LAYOUT, 'operator', 1)).toBe(DEFAULT_LAYOUT);
    expect(isDefaultLayout(moveModule(up, 'weighin', 1))).toBe(true);
  });
});
