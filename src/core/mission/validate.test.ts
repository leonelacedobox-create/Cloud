import { describe, expect, it } from 'vitest';
import { validateDeadline, validateTarget, validateWeight } from './validate';

describe('validación de misión', () => {
  it('peso', () => {
    expect(validateWeight(92)).toBeNull();
    expect(validateWeight(null)).not.toBeNull();
    expect(validateWeight(20)).not.toBeNull();
    expect(validateWeight(400)).not.toBeNull();
  });
  it('objetivo menor al actual', () => {
    expect(validateTarget(92, 80)).toBeNull();
    expect(validateTarget(92, 92)).toMatch(/MENOR/);
    expect(validateTarget(92, 100)).toMatch(/MENOR/);
  });
  it('fecha límite con ventana mínima y máxima', () => {
    expect(validateDeadline('2027-01-01', '2026-12-17')).toBeNull();
    expect(validateDeadline('2026-12-20', '2026-12-17')).toMatch(/Mínimo/);
    expect(validateDeadline('2029-01-01', '2026-12-17')).toMatch(/excusa/);
    expect(validateDeadline('basura', '2026-12-17')).toMatch(/inválida/);
  });
});
