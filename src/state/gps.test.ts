import { describe, expect, it } from 'vitest';
import { statusFor } from './gps';

describe('statusFor', () => {
  it('fijada con buena precisión, débil si no', () => {
    const f = { lat: 0, lon: 0, t: 0, alt: null, speed: null };
    expect(statusFor({ ...f, acc: 8 })).toBe('locked');
    expect(statusFor({ ...f, acc: 60 })).toBe('weak');
  });
});
