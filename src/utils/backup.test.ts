import { expect, it } from 'vitest';
import { INITIAL_MACHINES } from '../data/machines';
import { DEFAULT_SETTINGS, parseBackup, serializeBackup } from './backup';
import type { GymData } from './backup';
import { fromKg, toKg } from './units';
import { startWorkout } from './workout';

const routine = {
  id: 'r', name: 'Pierna',
  items: [{ id: 'i', machineId: 'prensa-piernas', targetSets: 2, targetReps: 10, targetWeight: 80, restSeconds: 90 }],
};
const data: GymData = {
  machines: [{ ...INITIAL_MACHINES[0]!, imageUrl: 'data:image/jpeg;base64,AAAA', isCustomImage: true }],
  routines: [routine],
  sessions: [startWorkout(routine, 0).session],
  settings: { ...DEFAULT_SETTINGS, unit: 'lb' },
};

it('exporta e importa sin perder nada', () => {
  expect(parseBackup(serializeBackup(data))).toEqual(data);
});

it('rechaza archivos ajenos, dañados o con imágenes peligrosas', () => {
  expect(() => parseBackup('hola')).toThrow('no es una copia');
  expect(() => parseBackup('{}')).toThrow('no es una copia');
  const broken = (change: object) => serializeBackup({ ...data, ...change } as GymData);
  expect(() => parseBackup(broken({ routines: null }))).toThrow('rutina');
  expect(() =>
    parseBackup(broken({ machines: [{ ...data.machines[0]!, imageUrl: 'javascript:alert(1)' }] })),
  ).toThrow('imagen');
});

it('las libras escritas se conservan al convertir a kg y volver', () => {
  for (const lb of [2.5, 45, 132.5, 135, 400]) expect(fromKg(toKg(lb, 'lb'), 'lb')).toBe(lb);
  expect(fromKg(1.25, 'kg')).toBe(1.25);
});
