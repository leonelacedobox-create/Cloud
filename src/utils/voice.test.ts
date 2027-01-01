import { describe, expect, it } from 'vitest';
import { getCardioCue, getRestCue, phrases } from './voice';

const base = {
  setNumber: 1,
  machineName: 'Press de Pecho en Máquina',
  muscleGroup: 'Pecho',
  weight: 60,
  unit: 'kg',
  reps: 12,
} as const;

describe('frases', () => {
  it('anuncia el inicio de la serie', () => {
    expect(phrases.setStart(base)).toBe(
      'Serie 1 de Press de Pecho en Máquina. 60 kilos, 12 repeticiones.',
    );
  });

  it('cuida decimales, singular y unidad', () => {
    expect(phrases.setStart({ ...base, weight: 62.5, reps: 1 })).toContain(
      '62,5 kilos, una repetición.',
    );
    expect(phrases.setStart({ ...base, weight: 135, unit: 'lb' })).toContain('135 libras');
  });

  it('omite el peso sin carga y usa minutos en cardio', () => {
    expect(
      phrases.setStart({ ...base, machineName: 'Elíptica', muscleGroup: 'Cardio', weight: 0, reps: 15 }),
    ).toBe('Serie 1 de Elíptica. 15 minutos.');
  });

  it('anuncia descanso y cambio de máquina', () => {
    expect(phrases.setComplete(90)).toBe('Serie completada. Descansa 90 segundos.');
    expect(phrases.restOver(2)).toBe('¡Tiempo! Comienza la serie 2.');
    expect(phrases.machineChange('Jalón al Pecho')).toBe(
      'Ejercicio finalizado. Pasa a: Jalón al Pecho.',
    );
  });
});

describe('getRestCue', () => {
  it('avisa una sola vez por umbral en una cuenta normal', () => {
    const cues = [];
    for (let s = 15; s > 0; s--) {
      const cue = getRestCue(s, s - 1);
      if (cue) cues.push([s - 1, cue]);
    }
    expect(cues).toEqual([[10, 'ten'], [5, 'five'], [0, 'end']]);
  });

  it('tolera saltos del temporizador y no da avisos falsos', () => {
    expect(getRestCue(12, 9)).toBe('ten');
    expect(getRestCue(20, 7)).toBeNull();
    expect(getRestCue(18, 3)).toBeNull();
    expect(getRestCue(12, -3)).toBe('end');
  });
});

it('avisos de cardio: mitad, último minuto y cinco segundos', () => {
  const cues = [];
  for (let s = 600; s > 0; s--) {
    const cue = getCardioCue(s, s - 1, 600);
    if (cue) cues.push([s - 1, cue]);
  }
  expect(cues).toEqual([[300, 'half'], [60, 'minute'], [5, 'five']]);
});
