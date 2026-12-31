import { expect, it } from 'vitest';
import { hasIllustration } from '../components/MachineIllustrations';
import { MUSCLE_GROUPS } from '../types/gym';
import { INITIAL_MACHINES } from './machines';

it('tiene al menos 20 máquinas con id único y cubre todos los grupos', () => {
  expect(INITIAL_MACHINES.length).toBeGreaterThanOrEqual(20);
  expect(new Set(INITIAL_MACHINES.map((m) => m.id)).size).toBe(INITIAL_MACHINES.length);
  expect(new Set(INITIAL_MACHINES.map((m) => m.muscleGroup))).toEqual(new Set(MUSCLE_GROUPS));
});

it('cada máquina tiene su propia ilustración', () => {
  expect(INITIAL_MACHINES.filter((m) => !hasIllustration(m.id))).toEqual([]);
});
