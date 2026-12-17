import { describe, expect, it } from 'vitest';
import { parseBio } from './BioFields';

const now = new Date('2026-12-17');

describe('parseBio', () => {
  it('valida y convierte', () => {
    expect(parseBio({ sex: 'm', birthYear: '1990', heightCm: '178', activity: 'ligero' }, now)).toEqual({
      bio: { sex: 'm', birthYear: 1990, heightCm: 178, activity: 'ligero' },
      error: null,
    });
  });
  it('errores', () => {
    expect(parseBio({ sex: null, birthYear: '1990', heightCm: '178', activity: 'ligero' }, now).error).toMatch(/sexo/);
    expect(parseBio({ sex: 'f', birthYear: '2020', heightCm: '178', activity: 'ligero' }, now).error).toMatch(/nacimiento/);
    expect(parseBio({ sex: 'f', birthYear: '1990', heightCm: '300', activity: 'ligero' }, now).error).toMatch(/rango/);
  });
});
