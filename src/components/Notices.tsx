import { useLocation } from 'react-router-dom';
import { useRegisterSW } from 'virtual:pwa-register/react';
import { useGymStore } from '../store/gym';

/** Avisos globales: fallo al guardar y versión nueva disponible. */
export function Notices() {
  const { pathname } = useLocation();
  const storageError = useGymStore((state) => state.storageError);
  const dismiss = useGymStore((state) => state.dismissStorageError);
  const training = useGymStore((state) => state.active !== null);
  const {
    needRefresh: [needRefresh, setNeedRefresh],
    updateServiceWorker,
  } = useRegisterSW();

  // Nunca se ofrece actualizar en mitad de un entrenamiento.
  const showUpdate = needRefresh && !training && pathname !== '/workout';
  if (!storageError && !showUpdate) return null;

  return (
    <div className="fixed inset-x-0 top-0 z-30 mx-auto max-w-2xl space-y-2 p-3 pt-[calc(0.75rem+env(safe-area-inset-top))]">
      {storageError && (
        <div role="alert" className="flex items-center gap-3 rounded-xl bg-red-900 p-3 shadow-lg">
          <p className="flex-1">{storageError}</p>
          <button type="button" className="btn bg-red-800" onClick={dismiss}>
            Entendido
          </button>
        </div>
      )}
      {showUpdate && (
        <div role="status" className="flex items-center gap-2 rounded-xl bg-slate-700 p-3 shadow-lg">
          <p className="flex-1">Hay una versión nueva.</p>
          <button type="button" className="btn" onClick={() => setNeedRefresh(false)}>
            Luego
          </button>
          <button type="button" className="btn-primary" onClick={() => void updateServiceWorker()}>
            Actualizar
          </button>
        </div>
      )}
    </div>
  );
}
