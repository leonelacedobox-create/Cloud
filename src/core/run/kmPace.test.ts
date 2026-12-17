import { describe, expect, it } from 'vitest';
import { kmPaceRows, paceDomain, paceProfile } from './kmPace';

const pts = (paces: number[]) => {
  // un punto cada 10 m; paces[i] = ritmo (s/km) del km i
  const out = [{ e: 0, d: 0 }];
  paces.forEach((p) => {
    for (let k = 0; k < 100; k++) {
      const last = out[out.length - 1]!;
      out.push({ e: last.e + p * 10, d: last.d + 10 });
    }
  });
  return out;
};

describe('ritmo por km', () => {
  it('perfil fino cada 100 m', () => {
    const prof = paceProfile(pts([300, 360]));
    expect(prof[0]).toEqual({ d: 200, paceS: 300 });
    expect(prof.at(-1)!.paceS).toBeCloseTo(360, 6);
    expect(prof.find((p) => p.d === 1100)!.paceS).toBeCloseTo(330, 6); // ventana mitad y mitad
  });
  it('filas por km con parcial', () => {
    const rows = kmPaceRows([300_000, 320_000], { distM: 400, durationMs: 140_000 });
    expect(rows).toEqual([
      { km: 1, from: 0, to: 1000, paceS: 300, partial: false },
      { km: 2, from: 1000, to: 2000, paceS: 320, partial: false },
      { km: 3, from: 2000, to: 2400, paceS: 350, partial: true },
    ]);
    expect(kmPaceRows([300_000], { distM: 50, durationMs: 20_000 })).toHaveLength(1);
    expect(kmPaceRows([300_000, 310_000], { distM: 300, durationMs: 4_000_000 })).toHaveLength(2); // final absurdo
  });
  it('dominio con aire e incluye el objetivo', () => {
    const rows = kmPaceRows([300_000, 320_000], null);
    expect(paceDomain(rows)).toEqual([290, 330]); // aire mínimo de 10 s
    const [lo] = paceDomain(rows, [270]);
    expect(lo).toBeLessThanOrEqual(270);
  });
});
