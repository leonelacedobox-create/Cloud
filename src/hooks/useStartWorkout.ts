import { useNavigate } from 'react-router-dom';
import { useGymStore } from '../store/gym';
import type { Routine } from '../types/gym';

/** Empieza una rutina y abre el entrenamiento. Confirma antes si ya hay otro en curso. */
export function useStartWorkout(): (routine: Routine) => void {
  const navigate = useNavigate();
  return (routine) => {
    const { active, finishWorkout, startWorkout } = useGymStore.getState();
    if (active) {
      const replace = window.confirm(
        `Tienes "${active.session.name}" en curso. ¿Terminarlo y empezar "${routine.name}"?`,
      );
      if (!replace) return;
      finishWorkout();
    }
    startWorkout(routine);
    void navigate('/workout');
  };
}
