import { Download, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { isBuiltIn, useGymStore } from '../store/gym';
import { MUSCLE_GROUPS } from '../types/gym';
import type { Machine, MuscleGroup } from '../types/gym';
import { createId } from '../utils/id';
import { downloadMachineCard } from '../utils/machineCard';
import { ImagePicker } from './ImagePicker';
import { Modal } from './Modal';
import { TargetFields } from './TargetFields';

const emptyMachine = (): Machine => ({
  id: createId(),
  name: '',
  muscleGroup: 'Pecho',
  description: '',
  imageUrl: '',
  isCustomImage: false,
  defaultWeight: 20,
  defaultReps: 12,
  defaultSets: 3,
  defaultRestSeconds: 60,
});

interface MachineModalProps {
  /** null: crear una máquina nueva. */
  machine: Machine | null;
  onClose: () => void;
}

export function MachineModal({ machine, onClose }: MachineModalProps) {
  const [draft, setDraft] = useState(() => machine ?? emptyMachine());
  const [cardError, setCardError] = useState(false);
  const unit = useGymStore((state) => state.settings.unit);
  const saveMachine = useGymStore((state) => state.saveMachine);
  const deleteMachine = useGymStore((state) => state.deleteMachine);

  const update = (change: Partial<Machine>) => setDraft((current) => ({ ...current, ...change }));

  const save = () => {
    saveMachine({ ...draft, name: draft.name.trim(), description: draft.description.trim() });
    onClose();
  };

  const remove = () => {
    if (window.confirm(`¿Eliminar "${draft.name}"? También se quitará de tus rutinas.`)) {
      deleteMachine(draft.id);
      onClose();
    }
  };

  const downloadCard = async () => {
    setCardError(false);
    try {
      await downloadMachineCard(draft, unit);
    } catch (error) {
      console.error(error);
      setCardError(true);
    }
  };

  return (
    <Modal title={machine ? machine.name : 'Nueva máquina'} onClose={onClose}>
      <form
        className="space-y-4"
        onSubmit={(event) => {
          event.preventDefault();
          save();
        }}
      >
        <ImagePicker
          machine={draft}
          onChange={(imageUrl) => update({ imageUrl, isCustomImage: imageUrl !== '' })}
        />
        <label className="block">
          <span className="mb-1 block text-xs font-medium text-slate-400">Nombre</span>
          <input
            className="field"
            required
            pattern=".*\S.*"
            title="Escribe un nombre"
            maxLength={60}
            value={draft.name}
            onChange={(event) => update({ name: event.target.value })}
          />
        </label>
        <label className="block">
          <span className="mb-1 block text-xs font-medium text-slate-400">Grupo muscular</span>
          <select
            className="field"
            value={draft.muscleGroup}
            onChange={(event) => {
              const muscleGroup = event.target.value as MuscleGroup;
              // En cardio no se muestra el peso: no debe quedar uno oculto.
              update({ muscleGroup, ...(muscleGroup === 'Cardio' && { defaultWeight: 0 }) });
            }}
          >
            {MUSCLE_GROUPS.map((group) => (
              <option key={group}>{group}</option>
            ))}
          </select>
        </label>
        <label className="block">
          <span className="mb-1 block text-xs font-medium text-slate-400">Descripción</span>
          <textarea
            className="field py-2"
            rows={3}
            maxLength={300}
            value={draft.description}
            onChange={(event) => update({ description: event.target.value })}
          />
        </label>
        <fieldset>
          <legend className="mb-2 font-semibold">Valores al añadirla a una rutina</legend>
          <TargetFields
            muscleGroup={draft.muscleGroup}
            value={{
              weight: draft.defaultWeight,
              reps: draft.defaultReps,
              sets: draft.defaultSets,
              rest: draft.defaultRestSeconds,
            }}
            onChange={({ weight, reps, sets, rest }) =>
              update({
                ...(weight !== undefined && { defaultWeight: weight }),
                ...(reps !== undefined && { defaultReps: reps }),
                ...(sets !== undefined && { defaultSets: sets }),
                ...(rest !== undefined && { defaultRestSeconds: rest }),
              })
            }
          />
        </fieldset>
        <button type="submit" className="btn-primary w-full text-lg">
          {machine ? 'Guardar cambios' : 'Agregar máquina'}
        </button>
        {machine && (
          <div className="flex gap-2">
            <button type="button" className="btn-secondary flex-1" onClick={() => void downloadCard()}>
              <Download size={20} /> Descargar ficha
            </button>
            {!isBuiltIn(machine.id) && (
              <button type="button" className="btn-danger" onClick={remove}>
                <Trash2 size={20} /> Eliminar
              </button>
            )}
          </div>
        )}
        {cardError && <p role="alert" className="text-sm text-red-300">No se pudo crear la ficha.</p>}
      </form>
    </Modal>
  );
}
