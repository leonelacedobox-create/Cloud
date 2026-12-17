import { describe, expect, it } from 'vitest';
import { APP_VERSION } from './app';

describe('APP_VERSION', () => {
  it('sigue el esquema 0.0.x / 0.1.0', () => {
    expect(APP_VERSION).toMatch(/^0\.\d+\.\d+$/);
  });
});
