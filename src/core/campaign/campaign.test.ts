import { describe, expect, it } from 'vitest';
import { campaignDay, campaignOf, ensureCampaign, mergeCampaigns, parseCampaigns, versionTag } from './campaign';

const at = (s: string) => new Date(s);

describe('campañas', () => {
  it('registra la campaña una sola vez, con la fecha del primer arranque', () => {
    const first = ensureCampaign([], 2, at('2026-12-17T10:00:00'));
    expect(first.added).toEqual({ n: 2, startedAt: at('2026-12-17T10:00:00').toISOString() });
    const again = ensureCampaign(first.list, 2, at('2026-12-20T10:00:00'));
    expect(again.added).toBeNull();
    expect(again.list).toBe(first.list);
    expect(campaignOf(again.list, 2)?.startedAt).toBe(at('2026-12-17T10:00:00').toISOString());
    expect(campaignOf(again.list, 3)).toBeNull();
  });

  it('día de campaña en días locales: 1 el día de inicio, sube a la medianoche', () => {
    const e = { n: 2, startedAt: at('2026-12-17T23:50:00').toISOString() };
    expect(campaignDay(e, at('2026-12-17T23:59:00'))).toBe(1);
    expect(campaignDay(e, at('2026-12-18T00:00:30'))).toBe(2);
    expect(campaignDay(e, at('2027-01-16T12:00:00'))).toBe(31);
    expect(campaignDay(e, at('2026-12-10T12:00:00'))).toBe(1); // reloj atrasado: nunca 0 ni negativo
  });

  it('valida lo guardado: descarta basura, ordena y deja la fecha más vieja por número', () => {
    expect(parseCampaigns(null)).toBeNull();
    expect(parseCampaigns({ n: 2 })).toBeNull();
    const list = parseCampaigns([
      { n: 2, startedAt: '2026-12-18T10:00:00.000Z' },
      { n: 1, startedAt: '2026-11-01T10:00:00.000Z' },
      { n: 2, startedAt: '2026-12-17T10:00:00.000Z' },
      { n: 0, startedAt: '2026-12-17T10:00:00.000Z' },
      { n: 3.5, startedAt: '2026-12-17T10:00:00.000Z' },
      { n: 4, startedAt: 'mañana' },
      'x',
    ]);
    expect(list).toEqual([
      { n: 1, startedAt: '2026-11-01T10:00:00.000Z' },
      { n: 2, startedAt: '2026-12-17T10:00:00.000Z' },
    ]);
  });

  it('combinar respaldos: unión por número, gana la fecha más vieja', () => {
    const cur = [{ n: 2, startedAt: '2026-12-20T10:00:00.000Z' }];
    const inc = [
      { n: 1, startedAt: '2026-11-01T10:00:00.000Z' },
      { n: 2, startedAt: '2026-12-17T10:00:00.000Z' },
    ];
    expect(mergeCampaigns(cur, inc)).toEqual(inc);
    expect(mergeCampaigns(cur, [])).toEqual(cur);
  });

  it('etiqueta de versión: campaña y versión, sin ambigüedad con la 0.0.1 de la campaña anterior', () => {
    expect(versionTag('0.0.1', 2)).toBe('C2 · v0.0.1');
    expect(versionTag('0.0.73', undefined)).toBe('v0.0.73');
  });
});
