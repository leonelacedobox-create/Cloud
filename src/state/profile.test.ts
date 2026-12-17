import { describe, expect, it } from 'vitest';
import { parseProfile } from './profile';

const ok = {
  startWeight: 92.4,
  targetWeight: 80,
  startDate: '2026-12-17T10:00:00.000Z',
  deadline: '2027-04-01',
  createdAt: '2026-12-17T10:00:00.000Z',
};

describe('parseProfile', () => {
  it('acepta un perfil válido y descarta campos extra', () => {
    expect(parseProfile({ ...ok, basura: 1 })).toEqual(ok);
  });
  it('rechaza perfiles incompletos o con tipos inválidos', () => {
    expect(parseProfile(null)).toBeNull();
    expect(parseProfile({ ...ok, startWeight: '92' })).toBeNull();
    expect(parseProfile({ ...ok, targetWeight: NaN })).toBeNull();
    expect(parseProfile({ ...ok, deadline: '' })).toBeNull();
  });
});
