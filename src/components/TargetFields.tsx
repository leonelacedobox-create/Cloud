import type { MuscleGroup } from '../types/gym';
import { useGymStore } from '../store/gym';
import { LIMITS } from '../utils/backup';
import { fromKg, toKg, weightStep } from '../utils/units';
import { NumberField } from './NumberField';

export interface Targets {
  /** En kg. */
  weight: number;
  reps: number;
  sets: number;
  rest: number;
}

interface TargetFieldsProps {
  muscleGroup: MuscleGroup;
  value: Targets;
  onChange: (change: Partial<Targets>) => void;
}

/** Peso, repeticiones, series y descanso; en cardio, minutos en lugar de repeticiones. */
export function TargetFields({ muscleGroup, value, onChange }: TargetFieldsProps) {
  const unit = useGymStore((state) => state.settings.unit);
  const isCardio = muscleGroup === 'Cardio';
  return (
    <div className="grid grid-cols-2 gap-3">
      {!isCardio && (
        <NumberField
          label={`Peso (${unit})`}
          value={fromKg(value.weight, unit)}
          onChange={(weight) => onChange({ weight: toKg(weight, unit) })}
          min={0}
          max={Math.floor(fromKg(LIMITS.weight, unit))}
          step={weightStep(unit)}
        />
      )}
      <NumberField
        label={isCardio ? 'Minutos' : 'Repeticiones'}
        value={value.reps}
        onChange={(reps) => onChange({ reps })}
        min={1}
        max={LIMITS.reps}
        step={1}
        integer
      />
      <NumberField
        label="Series"
        value={value.sets}
        onChange={(sets) => onChange({ sets })}
        min={1}
        max={LIMITS.sets}
        step={1}
        integer
      />
      <NumberField
        label="Descanso (s)"
        value={value.rest}
        onChange={(rest) => onChange({ rest })}
        min={0}
        max={LIMITS.rest}
        step={15}
        integer
      />
    </div>
  );
}
